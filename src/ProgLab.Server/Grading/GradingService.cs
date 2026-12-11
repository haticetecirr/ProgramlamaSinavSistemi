using System.Net;
using Microsoft.EntityFrameworkCore;
using ProgLab.Server.Data;
using ProgLab.Server.Data.Entities;
using ProgLab.Server.Logging;
using ProgLab.Server.Errors;
using ProgLab.Shared;
using ProgLab.Shared.Dtos;
using ProgLab.Shared.Enums;

namespace ProgLab.Server.Grading;

/// <summary>
/// Gönderim puanlama. Tekrar çalıştırılması aynı sonucu verir; eğitmenin elle verdiği puana dokunmaz.
/// Teslimde, otomatik teslimde ve elle düzeltmeden sonra, çağıranın işlemi içinde çalışır.
/// </summary>
public sealed class GradingService(AppDbContext db, IEnumerable<IGrader> graders, ActivityRecorder recorder, CodingGrader codingGrader)
{
    private const int MaxNoteLength = 300;

    private readonly Dictionary<QuestionType, IGrader> _graders = graders.ToDictionary(g => g.Type);

    // Süre sonunda bir sınavın tüm gönderimleri puanlanır: cevap anahtarı bir kez okunur.
    private readonly Dictionary<int, List<ExamQuestion>> _answerKeys = [];

    /// <summary>Cevapların puanını ve gönderimin toplamını yazar. Kaydetmek çağıranın işidir.</summary>
    public async Task<decimal> GradeSubmissionAsync(Submission submission, CancellationToken ct)
    {
        var questions = await GetAnswerKeyAsync(submission.ExamId, ct);
        var answers = await db.Answers.Where(a => a.SubmissionId == submission.Id).ToListAsync(ct);
        var officialRuns = await LatestOfficialRunsAsync(questions, answers, ct);

        var total = 0m;
        foreach (var question in questions)
        {
            var answer = answers.SingleOrDefault(a => a.ExamQuestionId == question.Id);
            if (answer?.GradedBy == GradedBy.Manual)
            {
                total += answer.Score ?? 0m;
                answer.IsProvisional = false;
                continue;
            }

            var result = question.Question!.Type == QuestionType.Coding
                ? codingGrader.Grade(question, answer is null ? null : officialRuns.GetValueOrDefault(answer.Id))
                : _graders[question.Question.Type].Grade(question, answer);
            total += result.Score;

            // Cevap satırı yoksa soru boş bırakılmıştır: toplama 0 olarak girer.
            if (answer is not null)
            {
                answer.Score = result.Score;
                answer.GradedBy = GradedBy.Auto;
                answer.IsProvisional = result.IsProvisional;
            }
        }

        submission.TotalScore = total;
        submission.GradedAt = DateTimeOffset.UtcNow;
        return total;
    }

    /// <summary>Elle düzeltme. Yalnızca klasik sorularda; toplam yeniden hesaplanır ve loglanır.</summary>
    public async Task<OverrideScoreResponse> OverrideScoreAsync(long answerId, OverrideScoreRequest request, int instructorId, IPAddress? ip, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);

        var submissionId = await db.Answers.AsNoTracking()
            .Where(a => a.Id == answerId)
            .Select(a => (long?)a.SubmissionId)
            .SingleOrDefaultAsync(ct)
            ?? throw new ApiException(StatusCodes.Status404NotFound, ErrorCodes.AnswerNotFound, "Cevap bulunamadı.");

        // Aynı anda gelen teslimle çakışmasın.
        await db.Database.ExecuteSqlInterpolatedAsync($"SELECT 1 FROM submissions WHERE id = {submissionId} FOR UPDATE", ct);

        var submission = await db.Submissions.Include(s => s.Student).SingleAsync(s => s.Id == submissionId, ct);
        var answer = await db.Answers
            .Include(a => a.ExamQuestion).ThenInclude(q => q!.Question)
            .SingleAsync(a => a.Id == answerId, ct);

        if (answer.ExamQuestion!.Question!.Type != QuestionType.Classic)
        {
            throw new ApiException(StatusCodes.Status409Conflict, ErrorCodes.NotClassicQuestion, "Elle düzeltme yalnızca klasik sorularda yapılır.");
        }

        if (submission.Status == SubmissionStatus.InProgress)
        {
            throw new ApiException(StatusCodes.Status409Conflict, ErrorCodes.InvalidState, "Teslim edilmemiş cevabın puanı düzeltilemez.");
        }

        var points = answer.ExamQuestion.Points;
        if (request.Score < 0 || request.Score > points || request.Score != decimal.Round(request.Score, 2))
        {
            throw new ApiException(StatusCodes.Status422UnprocessableEntity, ErrorCodes.ScoreOutOfRange, $"Puan 0 ile {points:0.##} arasında, en fazla iki ondalıklı olmalıdır.");
        }

        var note = string.IsNullOrWhiteSpace(request.Note) ? null : request.Note.Trim();
        if (note?.Length > MaxNoteLength)
        {
            throw new ApiException(StatusCodes.Status422UnprocessableEntity, ErrorCodes.InvalidRequest, $"Not en fazla {MaxNoteLength} karakter olabilir.");
        }

        var oldScore = answer.Score;
        answer.Score = request.Score;
        answer.GradedBy = GradedBy.Manual;
        answer.GradedNote = note;

        var total = await GradeSubmissionAsync(submission, ct);

        recorder.Add(
            ActivityEvents.ScoreOverridden,
            submission.ExamId,
            instructorId,
            submission,
            null,
            ip,
            new { answerId, oldScore, newScore = request.Score, note },
            $"{submission.Student!.Username}: {ExamLogWriter.FormatScore(oldScore ?? 0m)} -> {ExamLogWriter.FormatScore(request.Score)} puan, toplam {ExamLogWriter.FormatScore(total)}");

        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        await recorder.WriteFilesAsync(ct);

        return new OverrideScoreResponse(request.Score, total);
    }

    /// <summary>
    /// [F6] Tasarım 16.6: eğitmen bir resmi çalıştırmanın zaman/bellek karmaşıklığı için "uyumlu" veya "uyumsuz" kararı
    /// verir (null: kararı kaldır). Asıl amaç "Belirlenemedi" sonuçlarıdır; ölçümün yanlış sınıfladığı durumda da kullanılabilir.
    /// Gönderim aynı işlemde yeniden puanlanır ve karar loglanır.
    /// </summary>
    public async Task<ComplexityDecisionResponse> DecideComplexityAsync(long runId, ComplexityDecisionRequest request, int instructorId, IPAddress? ip, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);

        var target = await db.CodeRuns.AsNoTracking()
            .Where(r => r.Id == runId)
            .Select(r => new { r.Kind, r.AnswerId, r.Answer!.SubmissionId, r.Answer.ExamQuestion!.OrderNo })
            .SingleOrDefaultAsync(ct)
            ?? throw new ApiException(StatusCodes.Status404NotFound, ErrorCodes.CodeRunNotFound, "Çalıştırma bulunamadı.");

        if (target.Kind != RunKind.Official)
        {
            throw NotDecidable("Karar yalnızca teslimdeki resmi değerlendirme için verilir.");
        }

        // Aynı anda gelen teslim veya biten çalıştırmayla çakışmasın.
        await db.Database.ExecuteSqlInterpolatedAsync($"SELECT 1 FROM submissions WHERE id = {target.SubmissionId} FOR UPDATE", ct);

        var latest = await db.CodeRuns.Where(r => r.AnswerId == target.AnswerId && r.Kind == RunKind.Official).MaxAsync(r => r.Id, ct);
        if (latest != runId)
        {
            throw NotDecidable("Bu cevap için daha yeni bir resmi değerlendirme var; kararı onun için verin.");
        }

        var result = await db.ComplexityResults.SingleOrDefaultAsync(c => c.CodeRunId == runId, ct);
        if (result is null)
        {
            // [F8] Testler geçti ama ölçüm sonucu yok (ölçüm sırasında sunucu kapandı): eğitmen yine karar verebilsin.
            var measurable = await db.CodeRuns.AnyAsync(r => r.Id == runId && r.Status == RunStatus.Done && r.CompiledOk == true
                && r.TestResults.Any(t => t.Status == TestStatus.Ok), ct);
            if (!measurable)
            {
                throw NotDecidable("Bu çalıştırmada karmaşıklık ölçülmedi (değerlendirme bitmedi ya da hiç test geçmedi).");
            }

            result = new ComplexityResult
            {
                CodeRunId = runId,
                TimeStatus = ComplexityStatus.Undetermined,
                SpaceStatus = ComplexityStatus.Undetermined
            };
            db.ComplexityResults.Add(result);
        }

        var submission = await db.Submissions.Include(s => s.Student).SingleAsync(s => s.Id == target.SubmissionId, ct);
        var answer = await db.Answers.SingleAsync(a => a.Id == target.AnswerId, ct);
        var oldScore = answer.Score;

        result.InstructorTimeDecision = request.Time;
        result.InstructorSpaceDecision = request.Space;
        result.DecidedBy = request.Time is null && request.Space is null ? null : instructorId;
        await db.SaveChangesAsync(ct);

        decimal? total = submission.TotalScore;
        if (submission.Status != SubmissionStatus.InProgress)
        {
            total = await GradeSubmissionAsync(submission, ct);
        }

        static string Label(bool? decision) => decision switch { true => "uyumlu", false => "uyumsuz", null => "ölçüme göre" };
        recorder.Add(
            ActivityEvents.ComplexityDecided,
            submission.ExamId,
            instructorId,
            submission,
            null,
            ip,
            new { runId, time = request.Time, space = request.Space, oldScore, newScore = answer.Score },
            $"{submission.Student!.Username}: Soru {target.OrderNo} karmaşıklık kararı — zaman {Label(request.Time)}, bellek {Label(request.Space)}; " +
            $"puan {ExamLogWriter.FormatScore(oldScore ?? 0m)} -> {ExamLogWriter.FormatScore(answer.Score ?? 0m)}");

        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        await recorder.WriteFilesAsync(ct);

        return new ComplexityDecisionResponse(answer.Score, answer.IsProvisional, total);
    }

    private static ApiException NotDecidable(string message) =>
        new(StatusCodes.Status409Conflict, ErrorCodes.ComplexityNotDecidable, message);

    /// <summary>[FİNAL] Kod sorularında her cevabın en son resmi çalıştırması (bekleyen dahil) ve test sonuçları.</summary>
    private async Task<Dictionary<long, CodeRun>> LatestOfficialRunsAsync(List<ExamQuestion> questions, List<Answer> answers, CancellationToken ct)
    {
        var codingQuestionIds = questions.Where(q => q.Question!.Type == QuestionType.Coding).Select(q => q.Id).ToHashSet();
        var answerIds = answers.Where(a => codingQuestionIds.Contains(a.ExamQuestionId)).Select(a => a.Id).ToList();
        if (answerIds.Count == 0)
        {
            return [];
        }

        var latestIds = await db.CodeRuns
            .Where(r => answerIds.Contains(r.AnswerId) && r.Kind == RunKind.Official)
            .GroupBy(r => r.AnswerId)
            .Select(g => g.Max(r => r.Id))
            .ToListAsync(ct);

        return await db.CodeRuns.AsNoTracking()
            .Where(r => latestIds.Contains(r.Id))
            .Include(r => r.TestResults)
            .Include(r => r.ComplexityResult)
            .ToDictionaryAsync(r => r.AnswerId, ct);
    }

    private async Task<List<ExamQuestion>> GetAnswerKeyAsync(int examId, CancellationToken ct)
    {
        if (!_answerKeys.TryGetValue(examId, out var questions))
        {
            // Sınav kilitli soru sürümüne bağlıdır: bankadaki yeni sürüm puanı etkilemez.
            questions = await db.ExamQuestions.AsNoTracking()
                .Where(q => q.ExamId == examId)
                .Include(q => q.Question).ThenInclude(q => q!.Options)
                .Include(q => q.Question).ThenInclude(q => q!.AnswerKeys)
                .Include(q => q.Question).ThenInclude(q => q!.TestCases)
                .Include(q => q.Question).ThenInclude(q => q!.CodingSpec)
                .AsSplitQuery()
                .ToListAsync(ct);
            _answerKeys[examId] = questions;
        }

        return questions;
    }
}
