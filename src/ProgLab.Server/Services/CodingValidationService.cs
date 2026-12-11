using ProgLab.Runner;
using ProgLab.Runner.Compilation;
using ProgLab.Runner.Execution;
using ProgLab.Runner.Sandbox;
using ProgLab.Runner.Testing;
using ProgLab.Server.CodeRuns;
using ProgLab.Server.Errors;
using ProgLab.Shared;
using ProgLab.Shared.Dtos;
using ProgLab.Shared.Enums;

namespace ProgLab.Server.Services;

public sealed record ValidationTestCase(short OrderNo, string InputData, string ExpectedOutput, bool IsHidden);

/// <summary>Doğrulamada kullanılan soru ayarları (sınırlar ve karmaşıklık beklentisi).</summary>
public sealed record ValidationSpec(int TimeLimitMs, int MemoryLimitKb, string InputFormat, ComplexityClass ExpectedTime, ComplexityClass ExpectedSpace);

/// <summary>
/// [FİNAL] Tasarım 15.2 "Doğrula": eğitmenin örnek çözümünü test case'lerde çalıştırır; hatalı test case
/// yayından önce görünür (FT-06). Hiçbir şey veritabanına yazılmaz.
/// [F5] Örnek çözüm en az bir testi geçtiyse karmaşıklığı ölçülür ve beklenen karmaşıklıkla karşılaştırılır:
/// eğitmen, beklediği sınıfın ölçümle gerçekten görülüp görülmediğini yayından önce öğrenir.
/// </summary>
public sealed class CodingValidationService(
    RunnerOptions options,
    GccCompiler compiler,
    TestCaseRunner testRunner,
    ConcurrencyGate gate,
    ComplexityAnalyzer complexity,
    ILogger<CodingValidationService> logger)
{
    public async Task<CodingValidationResult> ValidateDraftAsync(ValidateCodingDraftRequest request, CancellationToken ct)
    {
        CodingQuestionRules.ValidateSpec(request.Coding);
        CodingQuestionRules.ValidateTestCases(request.TestCases);

        var tests = request.TestCases
            .Select((t, i) => new ValidationTestCase((short)(i + 1), t.InputData, t.ExpectedOutput, t.IsHidden)).ToList();
        var c = request.Coding;
        return await ValidateAsync(request.SolutionCode, tests, new ValidationSpec(c.TimeLimitMs, c.MemoryLimitKb, c.InputFormat,
            c.ExpectedTimeComplexity, c.ExpectedSpaceComplexity), ct);
    }

    public async Task<CodingValidationResult> ValidateAsync(string solutionCode, IReadOnlyList<ValidationTestCase> tests,
        ValidationSpec spec, CancellationToken ct)
    {
        var (timeLimitMs, memoryLimitKb) = (spec.TimeLimitMs, spec.MemoryLimitKb);
        CodingQuestionRules.ValidateSolution(solutionCode);

        // Örnek çözüm de öğrenci koduyla aynı kurallardan geçer; yasaklı çağrı varsa soru zaten çözülemez.
        var findings = SourceScanner.Scan(solutionCode).Select(f => new ScanFindingDto(f.Line, f.Token, f.Reason)).ToList();
        if (findings.Count > 0)
        {
            return new CodingValidationResult(false, findings, null, null, [], []);
        }

        if (ExecutableLocator.Find(options.GccPath) is null)
        {
            logger.LogError("gcc bulunamadı: {GccPath}", options.GccPath);
            throw new ApiException(StatusCodes.Status503ServiceUnavailable, ErrorCodes.CompilerUnavailable, "Sunucuda C derleyicisi (gcc) bulunamadı.");
        }

        using var work = WorkDirectory.Create(options.WorkRoot);
        using var slot = await gate.EnterJobAsync(ct);

        var compile = await compiler.CompileAsync(solutionCode, work, ct);
        var diagnostics = compile.Diagnostics.Select(d => new CompileDiagnosticDto(d.Line, d.Col, d.Severity, d.Message)).ToList();
        if (!compile.Ok)
        {
            return new CodingValidationResult(false, [], false, compile.CompilerOutput, diagnostics, []);
        }

        var checks = new List<TestCaseCheckDto>(tests.Count);
        foreach (var test in tests)
        {
            var outcome = await testRunner.RunAsync(compile.ExecutablePath!, work.Path,
                new TestCaseSpec(test.OrderNo, test.InputData, test.ExpectedOutput), timeLimitMs, memoryLimitKb, ct);
            checks.Add(new TestCaseCheckDto(test.OrderNo, test.IsHidden, outcome.Status, Preview(test.InputData),
                Preview(test.ExpectedOutput), outcome.ActualOutput, outcome.ExecTimeMs, outcome.PeakMemoryKb));
        }

        var passed = checks.All(c => c.Status == TestStatus.Ok);

        // Ölçüm tüm iş yuvalarını ister; kendi yuvamızı önce bırakırız (aksi halde kilitlenir).
        slot.Dispose();
        ComplexityCheckDto? complexityCheck = null;
        if (checks.Any(c => c.Status == TestStatus.Ok))
        {
            var outcome = await complexity.MeasureAsync(compile.ExecutablePath!, work.Path, spec.InputFormat, timeLimitMs, memoryLimitKb, null, ct);
            if (outcome is not null)
            {
                complexityCheck = new ComplexityCheckDto(
                    outcome.Time.Status, outcome.Time.Class, ComplexityAnalyzer.R2(outcome.Time),
                    ComplexityAnalyzer.Matches(outcome.Time, spec.ExpectedTime), outcome.Time.Reason,
                    outcome.Space.Status, outcome.Space.Class, ComplexityAnalyzer.R2(outcome.Space),
                    ComplexityAnalyzer.Matches(outcome.Space, spec.ExpectedSpace), outcome.Space.Reason,
                    outcome.Benchmark.StopReason);
            }
        }

        return new CodingValidationResult(passed, [], true, compile.CompilerOutput, diagnostics, checks, complexityCheck);
    }

    /// <summary>Büyük girdiler sonuç ekranında kısaltılır; tam hâli zaten eğitmenin formunda.</summary>
    private static string Preview(string text) =>
        text.Length > TestCaseRunner.StoredOutputLength ? text[..TestCaseRunner.StoredOutputLength] + "…" : text;
}
