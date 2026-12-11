using System.Net;
using Microsoft.EntityFrameworkCore;
using ProgLab.Runner;
using ProgLab.Runner.Compilation;
using ProgLab.Runner.Complexity;
using ProgLab.Runner.Execution;
using ProgLab.Runner.Sandbox;
using ProgLab.Runner.Testing;
using ProgLab.Server.Data;
using ProgLab.Server.Data.Entities;
using ProgLab.Server.Errors;
using ProgLab.Server.Grading;
using ProgLab.Server.Services;
using ProgLab.Shared;
using ProgLab.Shared.Dtos;
using ProgLab.Shared.Enums;

namespace ProgLab.Server.CodeRuns;

/// <summary>
/// [FİNAL] Tasarım 15.3: öğrencinin deneme isteği, kuyruktaki çalıştırmanın işlenmesi (tarama → derleme → testler)
/// ve sonuçların okunması. Deneme yalnızca açık testleri, resmi değerlendirme tüm testleri çalıştırır.
/// [F5] En az bir test geçtiyse karmaşıklık ölçülür (Tasarım 16.2); aynı soruda aynı kod daha önce ölçüldüyse
/// sonuç yeniden kullanılır (deneme ile teslimdeki resmi çalıştırma çoğu zaman aynı koddur).
/// </summary>
public sealed class CodeEvaluationService(
    AppDbContext db,
    SubmissionService submissions,
    CodeRunQueue queue,
    RunnerOptions options,
    GccCompiler compiler,
    TestCaseRunner testRunner,
    ConcurrencyGate gate,
    ComplexityAnalyzer complexity,
    GradingService grading,
    ExamNotifier notifier,
    ILogger<CodeEvaluationService> logger)
{
    /// <summary>
    /// Deneme: kod önce cevaba kaydedilir (otomatik kayıtla aynı kurallar), sonra hak kontrolü yapılıp kuyruğa alınır.
    /// K7: yalnızca derlenen denemeler haktan düşer; derleme hatalı veya taramada reddedilen deneme sayılmaz (FT-09).
    /// </summary>
    public async Task<RunCodeResponse> RequestTrialAsync(long submissionId, int examQuestionId, RunCodeRequest request, int studentId, IPAddress? ip, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.CodeText))
        {
            throw new ApiException(StatusCodes.Status422UnprocessableEntity, ErrorCodes.InvalidRequest, "Çalıştırmak için kod yazın.");
        }

        // Sahiplik, süre, teslim durumu, soru ve uzunluk kontrolleri burada yapılır.
        await submissions.SaveAnswerAsync(submissionId, examQuestionId, new SaveAnswerRequest(null, null, request.CodeText), studentId, ip, ct);

        await using var transaction = await db.Database.BeginTransactionAsync(ct);

        // Aynı öğrencinin aynı anda gelen iki isteği hakkı birlikte aşmasın.
        await db.Database.ExecuteSqlInterpolatedAsync($"SELECT 1 FROM submissions WHERE id = {submissionId} FOR UPDATE", ct);

        var answer = await db.Answers
            .Where(a => a.SubmissionId == submissionId && a.ExamQuestionId == examQuestionId)
            .Select(a => new { a.Id, a.ExamQuestion!.Question!.Type, a.Submission!.Exam!.MaxCodeRuns })
            .SingleAsync(ct);

        if (answer.Type != QuestionType.Coding)
        {
            throw new ApiException(StatusCodes.Status422UnprocessableEntity, ErrorCodes.NotCodingQuestion, "Bu soru bir kod sorusu değil.");
        }

        var trials = db.CodeRuns.Where(r => r.AnswerId == answer.Id && r.Kind == RunKind.Trial);
        if (await trials.AnyAsync(r => r.Status == RunStatus.Queued || r.Status == RunStatus.Running, ct))
        {
            throw new ApiException(StatusCodes.Status409Conflict, ErrorCodes.RunInProgress, "Önceki çalıştırmanız sürüyor.");
        }

        var used = await trials.CountAsync(r => r.CompiledOk == true, ct);
        if (answer.MaxCodeRuns is { } max && used >= max)
        {
            throw new ApiException(StatusCodes.Status409Conflict, ErrorCodes.RunLimit, "Bu soru için deneme hakkınız doldu.");
        }

        var run = OfficialRunScheduler.NewRun(answer.Id, RunKind.Trial, request.CodeText, DateTimeOffset.UtcNow);
        db.CodeRuns.Add(run);
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);

        var position = queue.Waiting;
        queue.Enqueue(run.Id);
        return new RunCodeResponse(run.Id, position);
    }

    /// <summary>Kuyruktan gelen işi yürütür. Zaten işlenmiş iş tekrar gelirse bir şey yapmaz.</summary>
    public async Task ExecuteAsync(long runId, CancellationToken ct)
    {
        var run = await db.CodeRuns
            .Include(r => r.Answer).ThenInclude(a => a!.Submission)
            .SingleOrDefaultAsync(r => r.Id == runId, ct);
        if (run is null || run.Status != RunStatus.Queued)
        {
            return;
        }

        // Sınav kilitli soru sürümüne bağlıdır: test case'ler o sürümden okunur.
        var questionId = await db.ExamQuestions.Where(q => q.Id == run.Answer!.ExamQuestionId).Select(q => q.QuestionId).SingleAsync(ct);
        var question = await db.Questions.AsNoTracking()
            .Include(q => q.CodingSpec)
            .Include(q => q.TestCases)
            .AsSplitQuery()
            .SingleAsync(q => q.Id == questionId, ct);

        run.Status = RunStatus.Running;
        run.StartedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct);

        var completed = await EvaluateAsync(run, question, ct);

        // Test geçtiyse çalıştırma ölçümden önce kapatıldı (bkz. EvaluateAsync); burada yalnızca kalanlar kapanır.
        if (run.Status == RunStatus.Running)
        {
            await FinishAsync(run, completed ? RunStatus.Done : RunStatus.Failed, ct);
        }
    }

    /// <summary>
    /// [F8] Ölçüm henüz bitmedi mi? Çalıştırma testlerden hemen sonra "bitti" olur; en az bir test geçtiyse karmaşıklık
    /// sonradan eklenir. Sunucu ölçüm sırasında kapanırsa bu durum kalıcı olur; istemci bir süre sonra beklemeyi bırakır,
    /// eğitmen kararıyla (resmi değerlendirmede) puan yine kesinleşebilir.
    /// </summary>
    public static bool IsComplexityPending(CodeRun run) =>
        run is { Status: RunStatus.Done, CompiledOk: true, ComplexityResult: null } && run.TestResults.Any(t => t.Status == TestStatus.Ok);

    /// <summary>Beklenmeyen hata: öğrenci sonsuza dek beklemesin, çalıştırma hatalı olarak kapanır.</summary>
    public async Task MarkFailedAsync(long runId, CancellationToken ct)
    {
        db.ChangeTracker.Clear();
        var run = await db.CodeRuns.Include(r => r.Answer).ThenInclude(a => a!.Submission).SingleOrDefaultAsync(r => r.Id == runId, ct);
        if (run is null || run.Status is RunStatus.Done or RunStatus.Failed)
        {
            return;
        }

        await FinishAsync(run, RunStatus.Failed, ct);
    }

    /// <summary>Öğrencinin kendi çalıştırması; gizli testler ve gizli test içerikleri hiç dönmez.</summary>
    public async Task<StudentCodeRunDto> GetForStudentAsync(long runId, int studentId, CancellationToken ct)
    {
        var run = await db.CodeRuns.AsNoTracking()
            .Include(r => r.Answer).ThenInclude(a => a!.Submission).ThenInclude(s => s!.Exam)
            .Include(r => r.Diagnostics)
            .Include(r => r.TestResults).ThenInclude(t => t.TestCase)
            .Include(r => r.ComplexityResult)
            .AsSplitQuery()
            .SingleOrDefaultAsync(r => r.Id == runId, ct)
            ?? throw RunNotFound();

        if (run.Answer!.Submission!.StudentId != studentId)
        {
            throw new ApiException(StatusCodes.Status403Forbidden, ErrorCodes.NotOwner, "Bu çalıştırma size ait değil.");
        }

        var used = await db.CodeRuns.CountAsync(r => r.AnswerId == run.AnswerId && r.Kind == RunKind.Trial && r.CompiledOk == true, ct);
        var tests = run.TestResults
            .Where(t => !t.TestCase!.IsHidden)
            .OrderBy(t => t.TestCase!.OrderNo)
            .Select(t => new StudentTestResultDto(t.TestCase!.OrderNo, t.Status, t.TestCase.InputData, t.TestCase.ExpectedOutput, t.ActualOutput, t.ExecTimeMs))
            .ToList();

        var c = run.ComplexityResult;
        return new StudentCodeRunDto(run.Id, run.Kind, run.Status, run.ScanRejected, run.CompiledOk, run.CompilerOutput,
            ToDiagnostics(run), tests, run.Answer.Submission.Exam!.MaxCodeRuns, used,
            c is null ? null : new StudentComplexityDto(c.TimeStatus, c.TimeClass, c.SpaceStatus, c.SpaceClass),
            IsComplexityPending(run));
    }

    /// <summary>Eğitmen için tam sonuç: kod, gizli testler dahil tüm sonuçlar.</summary>
    public async Task<CodeRunDto> GetForInstructorAsync(long runId, CancellationToken ct)
    {
        var run = await db.CodeRuns.AsNoTracking()
            .Include(r => r.Diagnostics)
            .Include(r => r.TestResults).ThenInclude(t => t.TestCase)
            .Include(r => r.ComplexityResult)
            .Include(r => r.Measurements)
            .Include(r => r.Answer).ThenInclude(a => a!.ExamQuestion).ThenInclude(q => q!.Question).ThenInclude(q => q!.CodingSpec)
            .AsSplitQuery()
            .SingleOrDefaultAsync(r => r.Id == runId, ct)
            ?? throw RunNotFound();

        var tests = run.TestResults.OrderBy(t => t.TestCase!.OrderNo)
            .Select(t => new TestResultDto(t.TestCaseId, t.TestCase!.OrderNo, t.TestCase.IsHidden, t.TestCase.Weight, t.Status, t.ExecTimeMs, t.PeakMemoryKb, t.ActualOutput))
            .ToList();

        return new CodeRunDto(run.Id, run.AnswerId, run.Kind, run.Status, run.CodeSnapshot, run.ScanRejected, run.CompiledOk,
            run.CompilerOutput, run.RequestedAt, run.StartedAt, run.FinishedAt, ToDiagnostics(run), tests, ToComplexityDto(run),
            IsComplexityPending(run));
    }

    private static ComplexityResultDto? ToComplexityDto(CodeRun run)
    {
        if (run.ComplexityResult is not { } c) return null;
        var spec = run.Answer?.ExamQuestion?.Question?.CodingSpec;
        var measurements = run.Measurements.OrderBy(m => m.N).ThenBy(m => m.RepeatNo)
            .Select(m => new ComplexityMeasurementDto(m.N, m.RepeatNo, m.ExecTimeMs, m.PeakMemoryKb, m.TimedOut))
            .ToList();
        return new ComplexityResultDto(c.TimeStatus, c.TimeClass, c.TimeFitR2, c.TimeMatches, c.SpaceStatus, c.SpaceClass,
            c.SpaceFitR2, c.SpaceMatches, spec?.ExpectedTimeComplexity, spec?.ExpectedSpaceComplexity,
            c.InstructorTimeDecision, c.InstructorSpaceDecision, measurements);
    }

    /// <summary>Sonuçları çalıştırmaya ekler. Değerlendirme yapılamadıysa (derleyici yok) false döner.</summary>
    private async Task<bool> EvaluateAsync(CodeRun run, Question question, CancellationToken ct)
    {
        // 1. Tarama: yasaklı çağrı varsa derlenmez; satır numarasıyla gösterilir.
        var findings = SourceScanner.Scan(run.CodeSnapshot);
        if (findings.Count > 0)
        {
            run.ScanRejected = true;
            run.Diagnostics.AddRange(findings.Select(f => new CompileDiagnostic
            {
                Line = f.Line,
                Severity = DiagnosticSeverity.Error,
                Message = $"İzin verilmeyen kullanım: {f.Token} ({f.Reason})"
            }));
            return true;
        }

        if (ExecutableLocator.Find(options.GccPath) is null)
        {
            logger.LogError("gcc bulunamadı: {GccPath}", options.GccPath);
            run.CompilerOutput = "Sunucuda C derleyicisi (gcc) bulunamadı. Eğitmeninize bildirin.";
            return false;
        }

        using var work = WorkDirectory.Create(options.WorkRoot);
        using var slot = await gate.EnterJobAsync(ct);

        // 2. Derleme.
        var compile = await compiler.CompileAsync(run.CodeSnapshot, work, ct);
        run.CompiledOk = compile.Ok;
        run.CompilerOutput = compile.CompilerOutput;
        run.Diagnostics.AddRange(compile.Diagnostics.Select(d => new CompileDiagnostic
        {
            Line = d.Line,
            Col = d.Col,
            Severity = d.Severity,
            Message = d.Message
        }));
        if (!compile.Ok)
        {
            return true;
        }

        // 3. Testler: deneme yalnızca açık testleri, resmi değerlendirme hepsini çalıştırır.
        var spec = question.CodingSpec!;
        var tests = question.TestCases
            .Where(t => run.Kind == RunKind.Official || !t.IsHidden)
            .OrderBy(t => t.OrderNo);
        foreach (var test in tests)
        {
            var outcome = await testRunner.RunAsync(compile.ExecutablePath!, work.Path,
                new TestCaseSpec(test.Id, test.InputData, test.ExpectedOutput), spec.TimeLimitMs, spec.MemoryLimitKb, ct);
            run.TestResults.Add(new TestResult
            {
                TestCaseId = test.Id,
                Status = outcome.Status,
                ExecTimeMs = outcome.ExecTimeMs,
                PeakMemoryKb = outcome.PeakMemoryKb,
                ActualOutput = outcome.ActualOutput
            });
        }

        // 4. Karmaşıklık: hatalı çıktı veren programın karmaşıklığı anlamlı değildir; en az bir test geçmeli (Tasarım 16.2).
        //    Ölçüm tüm iş yuvalarını ister: kendi yuvamızı bırakmadan beklersek kilitlenir. Çalışma klasörü yaşamaya devam eder.
        slot.Dispose();
        if (run.TestResults.Any(t => t.Status == TestStatus.Ok))
        {
            // [F8] K6 kararı: ölçümler sırayla yapıldığı için 60 öğrenci aynı anda çalıştırınca sonuncusu testleri ~1 dk sonra
            // görüyordu. Derleme ve test sonuçları önce kaydedilip bildirilir; karmaşıklık ölçüm bitince ayrıca eklenir.
            await FinishAsync(run, RunStatus.Done, ct);
            await AddComplexityAsync(run, question, compile.ExecutablePath!, work.Path, ct);
            await FinishComplexityAsync(run, ct);
        }

        return true;
    }

    /// <summary>
    /// Ölçüm sonucunu çalıştırmaya ekler. Aynı soruda aynı kodun sonucu varsa (ör. deneme → resmi teslim) yeniden kullanılır.
    /// Ölçüm hata verirse çalıştırma yine tamamlanır; karmaşıklık "Belirlenemedi" olur ve eğitmen kararına kalır.
    /// </summary>
    private async Task AddComplexityAsync(CodeRun run, Question question, string executablePath, string workDirectory, CancellationToken ct)
    {
        var spec = question.CodingSpec!;
        var previous = await db.CodeRuns.AsNoTracking()
            .Where(r => r.Id != run.Id && r.CodeHash == run.CodeHash && r.ComplexityResult != null && r.Answer!.ExamQuestion!.QuestionId == question.Id)
            .OrderByDescending(r => r.Id)
            .Select(r => new { Result = r.ComplexityResult!, r.Measurements })
            .FirstOrDefaultAsync(ct);
        if (previous is not null)
        {
            run.ComplexityResult = new ComplexityResult
            {
                TimeClass = previous.Result.TimeClass,
                TimeFitR2 = previous.Result.TimeFitR2,
                TimeStatus = previous.Result.TimeStatus,
                TimeMatches = previous.Result.TimeMatches,
                SpaceClass = previous.Result.SpaceClass,
                SpaceFitR2 = previous.Result.SpaceFitR2,
                SpaceStatus = previous.Result.SpaceStatus,
                SpaceMatches = previous.Result.SpaceMatches
            };
            run.Measurements.AddRange(previous.Measurements.Select(m => new ComplexityMeasurement
            {
                BenchmarkInputId = m.BenchmarkInputId,
                N = m.N,
                RepeatNo = m.RepeatNo,
                ExecTimeMs = m.ExecTimeMs,
                PeakMemoryKb = m.PeakMemoryKb,
                TimedOut = m.TimedOut
            }));
            return;
        }

        var inputIds = new Dictionary<int, int>();
        ComplexityOutcome? outcome;
        try
        {
            outcome = await complexity.MeasureAsync(executablePath, workDirectory, spec.InputFormat, spec.TimeLimitMs, spec.MemoryLimitKb,
                async (n, token) =>
                {
                    var (id, input) = await GetOrCreateBenchmarkInputAsync(question.Id, InputFormat.Parse(spec.InputFormat), n, token);
                    inputIds[n] = id;
                    return input;
                }, ct);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            logger.LogError(e, "Karmaşıklık ölçümü başarısız (çalıştırma {RunId})", run.Id);
            outcome = null;
        }

        // [F6] Ölçülemediyse sonuç "Belirlenemedi" olarak yazılır: eğitmen karar verebilsin, puan geçici kalsın.
        if (outcome is null)
        {
            run.Measurements.Clear();
            run.ComplexityResult = new ComplexityResult
            {
                TimeStatus = ComplexityStatus.Undetermined,
                SpaceStatus = ComplexityStatus.Undetermined
            };
            return;
        }

        var baseline = outcome.Benchmark.BaselineMemoryKb ?? 0;
        run.Measurements.AddRange(outcome.Benchmark.Samples
            .Where(s => inputIds.ContainsKey(s.N))
            .Select(s => new ComplexityMeasurement
            {
                BenchmarkInputId = inputIds[s.N],
                N = s.N,
                RepeatNo = s.RepeatNo,
                ExecTimeMs = s.ExecTimeMs is { } ms ? Math.Round((decimal)ms, 3) : null,
                PeakMemoryKb = s.PeakMemoryKb is { } kb ? (int)Math.Max(0, kb - baseline) : null,
                TimedOut = s.TimedOut
            }));
        run.ComplexityResult = new ComplexityResult
        {
            TimeClass = outcome.Time.Class,
            TimeFitR2 = ComplexityAnalyzer.R2(outcome.Time),
            TimeStatus = outcome.Time.Status,
            TimeMatches = ComplexityAnalyzer.Matches(outcome.Time, spec.ExpectedTimeComplexity),
            SpaceClass = outcome.Space.Class,
            SpaceFitR2 = ComplexityAnalyzer.R2(outcome.Space),
            SpaceStatus = outcome.Space.Status,
            SpaceMatches = ComplexityAnalyzer.Matches(outcome.Space, spec.ExpectedSpaceComplexity)
        };
    }

    /// <summary>
    /// Tasarım 16.2 madde 2: ölçüm girdileri soru başına sabit tohumla bir kez üretilir ve saklanır; aynı sorudaki
    /// herkes aynı girdilerle ölçülür. Aynı anda iki ekleme olursa benzersiz indeks sayesinde biri kazanır.
    /// </summary>
    private async Task<(int Id, BenchmarkInputData Input)> GetOrCreateBenchmarkInputAsync(int questionId, InputFormat format, int n, CancellationToken ct)
    {
        var seed = InputGenerator.SeedFor(n);
        var existing = await FindBenchmarkInputAsync(questionId, n, seed, ct);
        if (existing is null)
        {
            var data = InputGenerator.Generate(format, n, seed);
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"""
                 INSERT INTO benchmark_inputs (question_id, n, seed, input_data, created_at)
                 VALUES ({questionId}, {n}, {seed}, {data}, {DateTimeOffset.UtcNow})
                 ON CONFLICT (question_id, n, seed) DO NOTHING
                 """, ct);
            existing = await FindBenchmarkInputAsync(questionId, n, seed, ct)
                       ?? throw new InvalidOperationException("Ölçüm girdisi kaydedilemedi.");
        }

        return (existing.Value.Id, new BenchmarkInputData(n, seed, existing.Value.Data));
    }

    private async Task<(int Id, string Data)?> FindBenchmarkInputAsync(int questionId, int n, int seed, CancellationToken ct)
    {
        var row = await db.BenchmarkInputs.AsNoTracking()
            .Where(b => b.QuestionId == questionId && b.N == n && b.Seed == seed)
            .Select(b => new { b.Id, b.InputData })
            .SingleOrDefaultAsync(ct);
        return row is null ? null : (row.Id, row.InputData);
    }

    /// <summary>
    /// Sonucu kaydeder. Resmi değerlendirmede gönderim aynı işlemde yeniden puanlanır: "bitti" görünen bir
    /// çalıştırmanın puanı hiçbir an eksik okunmaz. Sonra öğrenciye bildirim gider.
    /// </summary>
    private async Task FinishAsync(CodeRun run, RunStatus status, CancellationToken ct)
    {
        var submissionId = run.Answer!.SubmissionId;
        var studentId = run.Answer.Submission!.StudentId;
        var finished = new CodeRunFinishedEvent(run.Id, run.Answer.ExamQuestionId, status);

        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        if (run.Kind == RunKind.Official)
        {
            await db.Database.ExecuteSqlInterpolatedAsync($"SELECT 1 FROM submissions WHERE id = {submissionId} FOR UPDATE", ct);
        }

        run.Status = status;
        run.FinishedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct);

        if (run.Kind == RunKind.Official)
        {
            db.ChangeTracker.Clear();
            var submission = await db.Submissions.SingleAsync(s => s.Id == submissionId, ct);

            // Ödev yeniden açıldıysa (öğrenci teslimden sonra düzenledi) puan bir sonraki teslimde hesaplanır.
            if (submission.Status != SubmissionStatus.InProgress)
            {
                await grading.GradeSubmissionAsync(submission, ct);
                await db.SaveChangesAsync(ct);
            }
        }

        await transaction.CommitAsync(ct);
        await notifier.CodeRunFinishedAsync(studentId, finished);
    }

    /// <summary>
    /// [F8] Ölçüm sonucunu kaydeder; resmi değerlendirmede gönderim aynı işlemde yeniden puanlanır (geçici puan kesinleşir
    /// veya "Belirlenemedi" ise eğitmen kararına kalır). Öğrenciye ikinci kez <c>CodeRunFinished</c> gider.
    /// </summary>
    private async Task FinishComplexityAsync(CodeRun run, CancellationToken ct)
    {
        if (run.ComplexityResult is not { } result)
        {
            return;
        }

        var measurements = run.Measurements.ToList();
        var submissionId = run.Answer!.SubmissionId;
        var studentId = run.Answer.Submission!.StudentId;
        var finished = new CodeRunFinishedEvent(run.Id, run.Answer.ExamQuestionId, RunStatus.Done);

        // Çalıştırma önceki adımda kaydedildi (resmi değerlendirmede izleyici de temizlendi): sonuç yeni satırlar olarak eklenir.
        db.ChangeTracker.Clear();
        result.CodeRunId = run.Id;
        result.CodeRun = null;
        foreach (var m in measurements)
        {
            m.CodeRunId = run.Id;
            m.CodeRun = null;
            m.BenchmarkInput = null;
        }

        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        if (run.Kind == RunKind.Official)
        {
            await db.Database.ExecuteSqlInterpolatedAsync($"SELECT 1 FROM submissions WHERE id = {submissionId} FOR UPDATE", ct);
        }

        // Eğitmen ölçüm sürerken karar verdiyse satır zaten vardır: ölçülen değerler yazılır, karar korunur.
        var existing = await db.ComplexityResults.SingleOrDefaultAsync(c => c.CodeRunId == run.Id, ct);
        if (existing is null)
        {
            db.ComplexityResults.Add(result);
        }
        else
        {
            existing.TimeClass = result.TimeClass;
            existing.TimeFitR2 = result.TimeFitR2;
            existing.TimeStatus = result.TimeStatus;
            existing.TimeMatches = result.TimeMatches;
            existing.SpaceClass = result.SpaceClass;
            existing.SpaceFitR2 = result.SpaceFitR2;
            existing.SpaceStatus = result.SpaceStatus;
            existing.SpaceMatches = result.SpaceMatches;
        }

        db.ComplexityMeasurements.AddRange(measurements);
        await db.SaveChangesAsync(ct);

        if (run.Kind == RunKind.Official)
        {
            db.ChangeTracker.Clear();
            var submission = await db.Submissions.SingleAsync(s => s.Id == submissionId, ct);
            if (submission.Status != SubmissionStatus.InProgress)
            {
                await grading.GradeSubmissionAsync(submission, ct);
                await db.SaveChangesAsync(ct);
            }
        }

        await transaction.CommitAsync(ct);
        await notifier.CodeRunFinishedAsync(studentId, finished);
    }

    private static List<CodeDiagnosticDto> ToDiagnostics(CodeRun run) => run.Diagnostics
        .OrderBy(d => d.Line ?? int.MaxValue).ThenBy(d => d.Col ?? 0).ThenBy(d => d.Id)
        .Select(d => new CodeDiagnosticDto(d.Line, d.Col, d.Severity, d.Message))
        .ToList();

    private static ApiException RunNotFound() =>
        new(StatusCodes.Status404NotFound, ErrorCodes.CodeRunNotFound, "Çalıştırma bulunamadı.");
}
