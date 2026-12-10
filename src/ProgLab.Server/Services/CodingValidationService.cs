using ProgLab.Runner;
using ProgLab.Runner.Compilation;
using ProgLab.Runner.Execution;
using ProgLab.Runner.Sandbox;
using ProgLab.Runner.Testing;
using ProgLab.Server.Errors;
using ProgLab.Shared;
using ProgLab.Shared.Dtos;
using ProgLab.Shared.Enums;

namespace ProgLab.Server.Services;

public sealed record ValidationTestCase(short OrderNo, string InputData, string ExpectedOutput, bool IsHidden);

/// <summary>
/// [FİNAL] Tasarım 15.2 "Doğrula": eğitmenin örnek çözümünü test case'lerde çalıştırır; hatalı test case
/// yayından önce görünür (FT-06). Hiçbir şey veritabanına yazılmaz. Karmaşıklık uyumu F5'te eklenecek.
/// </summary>
public sealed class CodingValidationService(
    RunnerOptions options,
    GccCompiler compiler,
    TestCaseRunner testRunner,
    ConcurrencyGate gate,
    ILogger<CodingValidationService> logger)
{
    public async Task<CodingValidationResult> ValidateDraftAsync(ValidateCodingDraftRequest request, CancellationToken ct)
    {
        CodingQuestionRules.ValidateSpec(request.Coding);
        CodingQuestionRules.ValidateTestCases(request.TestCases);

        var tests = request.TestCases
            .Select((t, i) => new ValidationTestCase((short)(i + 1), t.InputData, t.ExpectedOutput, t.IsHidden)).ToList();
        return await ValidateAsync(request.SolutionCode, tests, request.Coding.TimeLimitMs, request.Coding.MemoryLimitKb, ct);
    }

    public async Task<CodingValidationResult> ValidateAsync(string solutionCode, IReadOnlyList<ValidationTestCase> tests,
        int timeLimitMs, int memoryLimitKb, CancellationToken ct)
    {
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

        using var slot = await gate.EnterJobAsync(ct);
        using var work = WorkDirectory.Create(options.WorkRoot);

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
        return new CodingValidationResult(passed, [], true, compile.CompilerOutput, diagnostics, checks);
    }

    /// <summary>Büyük girdiler sonuç ekranında kısaltılır; tam hâli zaten eğitmenin formunda.</summary>
    private static string Preview(string text) =>
        text.Length > TestCaseRunner.StoredOutputLength ? text[..TestCaseRunner.StoredOutputLength] + "…" : text;
}
