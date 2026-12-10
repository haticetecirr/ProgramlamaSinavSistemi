using System.Text;
using ProgLab.Runner.Execution;
using ProgLab.Shared.Enums;

namespace ProgLab.Runner.Testing;

/// <summary>Bir test case: girdi ve beklenen çıktı. Kimlik, sonucu veritabanındaki satırla eşlemek içindir.</summary>
public sealed record TestCaseSpec(int Id, string Input, string ExpectedOutput);

/// <summary>test_results satırına karşılık gelir.</summary>
public sealed record TestCaseOutcome(int TestCaseId, TestStatus Status, decimal? ExecTimeMs, int? PeakMemoryKb, string ActualOutput);

/// <summary>Derlenmiş programı test case'lerde çalıştırır ve sonucu OK/WA/TLE/MLE/RE olarak sınıflar.</summary>
public sealed class TestCaseRunner(IProcessSandbox sandbox, RunnerOptions options)
{
    /// <summary>Veritabanında saklanan çıktı en fazla 4096 karakterdir (test_results.actual_output).</summary>
    public const int StoredOutputLength = 4096;

    public async Task<TestCaseOutcome> RunAsync(string executablePath, string workingDirectory, TestCaseSpec testCase,
        int timeLimitMs, int memoryLimitKb, CancellationToken cancellationToken = default)
    {
        var request = new SandboxRequest(executablePath, [], workingDirectory, Encoding.UTF8.GetBytes(testCase.Input),
            ExtraPathDirectory: Path.GetDirectoryName(ExecutableLocator.Find(options.GccPath)));
        var limits = new ExecutionLimits(timeLimitMs, memoryLimitKb, MaxProcesses: 1, options.MaxOutputBytes, options.WallClockGraceMs);
        var result = await sandbox.RunAsync(request, limits, cancellationToken);

        var output = Encoding.UTF8.GetString(result.StandardOutput);
        var status = Classify(result, testCase.ExpectedOutput, output);
        var stored = output.Length > StoredOutputLength ? output[..StoredOutputLength] : output;
        var time = status == TestStatus.TimeLimitExceeded ? (decimal?)null : Math.Round((decimal)result.ElapsedMs, 3);
        var memory = result.PeakMemoryKb is { } kb ? (int?)Math.Min(kb, int.MaxValue) : null;
        return new TestCaseOutcome(testCase.Id, status, time, memory, stored);
    }

    /// <summary>Öncelik: bellek aşımı, süre aşımı, çalışma hatası (çıkış kodu ≠ 0 veya çıktı sınırı), sonra çıktı karşılaştırma.</summary>
    public static TestStatus Classify(ExecutionResult result, string expectedOutput, string actualOutput)
    {
        if (result.MemoryLimitExceeded) return TestStatus.MemoryLimitExceeded;
        if (result.TimedOut) return TestStatus.TimeLimitExceeded;
        if (result.OutputLimitExceeded || result.ExitCode != 0) return TestStatus.RuntimeError;
        return OutputComparer.Matches(expectedOutput, actualOutput) ? TestStatus.Ok : TestStatus.WrongAnswer;
    }
}
