using System.Diagnostics;
using ProgLab.Runner.Compilation;
using ProgLab.Runner.Execution;
using ProgLab.Runner.Sandbox;
using ProgLab.Runner.Testing;
using ProgLab.Shared.Enums;

namespace ProgLab.Runner.Tests;

/// <summary>
/// Gerçek gcc ve gerçek sandbox ile uçtan uca denemeler (FT-01 – FT-04 ve ek güvenlik durumları).
/// Bu sınıftaki kodlar taramayı (SourceScanner) bilerek atlar: amaç, tarama aşılsa bile sandbox'ın korumasını görmektir.
/// </summary>
public sealed class GccSandboxTests : IDisposable
{
    private const int DefaultTimeMs = 2000;
    private const int DefaultMemoryKb = 262144;

    private readonly string _root = Path.Combine(Path.GetTempPath(), "proglab-runner-tests", Guid.NewGuid().ToString("N"));
    private readonly RunnerOptions _options;
    private readonly IProcessSandbox _sandbox = ProcessSandbox.ForCurrentPlatform();

    public GccSandboxTests() => _options = GccEnvironment.Options(_root);

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch (DirectoryNotFoundException) { }
    }

    [GccFact]
    public async Task ValidProgram_CompilesAndPassesTest()
    {
        var (compile, outcome) = await CompileAndRunAsync(EchoDouble, "21\n", "42");

        Assert.True(compile.Ok, compile.CompilerOutput);
        Assert.Equal(TestStatus.Ok, outcome!.Status);
        Assert.Equal("42\n", outcome.ActualOutput.Replace("\r\n", "\n"));
        Assert.NotNull(outcome.ExecTimeMs);
        Assert.True(outcome.PeakMemoryKb > 0);
    }

    [GccFact]
    public async Task WrongOutput_IsWrongAnswer()
    {
        var (_, outcome) = await CompileAndRunAsync(EchoDouble, "21\n", "43");

        Assert.Equal(TestStatus.WrongAnswer, outcome!.Status);
    }

    [GccFact]
    public async Task FT02_SyntaxError_IsReportedWithLineAndColumn_AndNotRun()
    {
        const string source = "#include <stdio.h>\nint main(void) {\n    int x = ;\n    return 0;\n}\n";

        var (compile, outcome) = await CompileAndRunAsync(source, "", "");

        Assert.False(compile.Ok);
        Assert.Null(outcome);
        var error = Assert.Single(compile.Diagnostics, d => d.Severity == DiagnosticSeverity.Error);
        Assert.Equal(3, error.Line);
        Assert.Equal(13, error.Col);
        Assert.DoesNotContain(_root, compile.CompilerOutput, StringComparison.OrdinalIgnoreCase);
    }

    [GccFact]
    public async Task WarningOnly_StillCompiles_AndWarningIsReported()
    {
        const string source = "#include <stdio.h>\nint main(void) {\n    int unused;\n    printf(\"ok\\n\");\n    return 0;\n}\n";

        var (compile, outcome) = await CompileAndRunAsync(source, "", "ok");

        Assert.True(compile.Ok, compile.CompilerOutput);
        Assert.Contains(compile.Diagnostics, d => d.Severity == DiagnosticSeverity.Warning && d.Line == 3);
        Assert.Equal(TestStatus.Ok, outcome!.Status);
    }

    [GccFact]
    public async Task FT03_InfiniteLoop_IsTimeLimitExceeded_AndProcessIsKilled()
    {
        const string source = "int main(void) { volatile unsigned long i = 0; for (;;) i++; return 0; }\n";
        var stopwatch = Stopwatch.StartNew();

        var (_, outcome, directoryRemoved) = await CompileAndRunKeepingDirectoryCheckAsync(source, "", "", timeLimitMs: 1000);

        Assert.Equal(TestStatus.TimeLimitExceeded, outcome!.Status);
        Assert.Null(outcome.ExecTimeMs);
        Assert.True(stopwatch.Elapsed < TimeSpan.FromSeconds(15), $"Süre: {stopwatch.Elapsed}");
        // Windows çalışan bir .exe'nin silinmesine izin vermez; klasörün silinebilmesi sürecin gerçekten öldüğünü gösterir.
        Assert.True(directoryRemoved);
    }

    [GccFact]
    public async Task FT04_OneGigabyteAllocation_IsMemoryLimitExceeded()
    {
        const string source = """
            #include <stdlib.h>
            #include <string.h>
            #include <stdio.h>
            int main(void) {
                size_t size = (size_t)1024 * 1024 * 1024;
                char *p = malloc(size);
                if (p == NULL) { printf("NULL\n"); return 1; }
                memset(p, 1, size);
                printf("%d\n", p[size - 1]);
                return 0;
            }
            """;

        var (_, outcome) = await CompileAndRunAsync(source, "", "1");

        Assert.Equal(TestStatus.MemoryLimitExceeded, outcome!.Status);
    }

    [GccFact]
    public async Task MemoryWithinLimit_IsMeasured()
    {
        const string source = """
            #include <stdlib.h>
            #include <string.h>
            #include <stdio.h>
            int main(void) {
                size_t size = (size_t)64 * 1024 * 1024;
                char *p = malloc(size);
                memset(p, 1, size);
                printf("%d\n", p[size / 2]);
                return 0;
            }
            """;

        var (_, outcome) = await CompileAndRunAsync(source, "", "1");

        Assert.Equal(TestStatus.Ok, outcome!.Status);
        Assert.InRange(outcome.PeakMemoryKb!.Value, 64 * 1024, 200 * 1024);
    }

    [GccTheory]
    [InlineData("int main(void) { int *p = 0; *p = 5; return 0; }")]
    [InlineData("#include <stdio.h>\nint main(void) { volatile int z = 0; printf(\"%d\\n\", 10 / z); return 0; }")]
    [InlineData("#include <stdlib.h>\nint main(void) { exit(3); }")]
    [InlineData("int f(int n) { volatile char b[1024]; b[0] = (char)n; return f(n + 1) + b[0]; }\nint main(void) { return f(0); }")]
    public async Task Crashes_AreRuntimeError_WithoutHanging(string source)
    {
        var stopwatch = Stopwatch.StartNew();

        var (compile, outcome) = await CompileAndRunAsync(source, "", "");

        Assert.True(compile.Ok, compile.CompilerOutput);
        Assert.Equal(TestStatus.RuntimeError, outcome!.Status);
        Assert.True(stopwatch.Elapsed < TimeSpan.FromSeconds(15), $"Süre: {stopwatch.Elapsed}");
    }

    [GccFact]
    public async Task OutputFlood_IsCutAtLimit_AndIsRuntimeError()
    {
        const string source = "#include <stdio.h>\nint main(void) { for (;;) printf(\"0123456789\\n\"); return 0; }\n";

        var (_, outcome) = await CompileAndRunAsync(source, "", "");

        Assert.Equal(TestStatus.RuntimeError, outcome!.Status);
        Assert.Equal(TestCaseRunner.StoredOutputLength, outcome.ActualOutput.Length);
    }

    [GccFact]
    public async Task ChildProcess_CannotBeStarted_EvenIfScannerIsBypassed()
    {
        const string source = """
            #include <stdio.h>
            #include <stdlib.h>
            int main(void) {
                int r = system("echo GIZLI_KOMUT_CALISTI");
                printf("donus=%d\n", r);
                return 0;
            }
            """;
        Assert.NotEmpty(SourceScanner.Scan(source)); // gerçek akışta tarama zaten reddeder

        var (_, outcome) = await CompileAndRunAsync(source, "", "");

        Assert.DoesNotContain("GIZLI_KOMUT_CALISTI", outcome!.ActualOutput);
    }

    [GccFact]
    public async Task ServerEnvironmentVariables_AreNotVisibleToProgram()
    {
        Environment.SetEnvironmentVariable("PROGLAB_TEST_SECRET", "gizli-deger");
        const string source = """
            #include <stdio.h>
            #include <stdlib.h>
            int main(void) {
                const char *v = getenv("PROGLAB_TEST_SECRET");
                printf("%s\n", v ? v : "YOK");
                return 0;
            }
            """;

        var (_, outcome) = await CompileAndRunAsync(source, "", "YOK");

        Assert.Equal(TestStatus.Ok, outcome!.Status);
    }

    [GccFact]
    public async Task LargeInput_IsDeliveredWithoutDeadlock()
    {
        const string source = """
            #include <stdio.h>
            int main(void) {
                int n; long long sum = 0, x;
                if (scanf("%d", &n) != 1) return 1;
                for (int i = 0; i < n; i++) { scanf("%lld", &x); sum += x; }
                printf("%lld\n", sum);
                return 0;
            }
            """;
        const int n = 300_000;
        var input = n + "\n" + string.Join(' ', Enumerable.Range(1, n)) + "\n";

        var (_, outcome) = await CompileAndRunAsync(source, input, ((long)n * (n + 1) / 2).ToString(), timeLimitMs: 5000);

        Assert.Equal(TestStatus.Ok, outcome!.Status);
    }

    [GccFact]
    public async Task ProgramThatIgnoresLargeInput_StillFinishes()
    {
        var input = new string('9', 5 * 1024 * 1024);

        var (_, outcome) = await CompileAndRunAsync("#include <stdio.h>\nint main(void) { printf(\"x\\n\"); return 0; }\n", input, "x");

        Assert.Equal(TestStatus.Ok, outcome!.Status);
    }

    [GccFact]
    public async Task ParallelRuns_DoNotInterfere()
    {
        var gate = new ConcurrencyGate(_options.EffectiveParallelJobs);
        var tasks = Enumerable.Range(1, 8).Select(async i =>
        {
            using var _ = await gate.EnterJobAsync();
            var (_, outcome) = await CompileAndRunAsync(EchoDouble, i + "\n", (i * 2).ToString());
            return outcome!.Status;
        });

        var statuses = await Task.WhenAll(tasks);

        Assert.All(statuses, s => Assert.Equal(TestStatus.Ok, s));
    }

    [GccFact]
    public async Task ExecutionTime_IsMeasured()
    {
        const string source = """
            #include <stdio.h>
            int main(void) {
                volatile unsigned long long i, s = 0;
                for (i = 0; i < 300000000ULL; i++) s += i;
                printf("ok\n");
                return 0;
            }
            """;

        var (_, outcome) = await CompileAndRunAsync(source, "", "ok", timeLimitMs: 10_000);

        Assert.Equal(TestStatus.Ok, outcome!.Status);
        Assert.True(outcome.ExecTimeMs > 50, $"Süre: {outcome.ExecTimeMs} ms");
    }

    [Fact]
    public async Task MissingGcc_GivesClearError()
    {
        var options = new RunnerOptions { GccPath = Path.Combine(_root, "yok", "gcc.exe"), WorkRoot = _root };
        using var work = WorkDirectory.Create(_root);

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => new GccCompiler(options, _sandbox).CompileAsync(EchoDouble, work));
        Assert.Contains("gcc bulunamadı", error.Message);
    }

    private const string EchoDouble = "#include <stdio.h>\nint main(void) {\n    int n;\n    if (scanf(\"%d\", &n) != 1) return 1;\n    printf(\"%d\\n\", n * 2);\n    return 0;\n}\n";

    private async Task<(CompileResult Compile, TestCaseOutcome? Outcome)> CompileAndRunAsync(string source, string input, string expected,
        int timeLimitMs = DefaultTimeMs, int memoryLimitKb = DefaultMemoryKb)
    {
        var (compile, outcome, _) = await CompileAndRunKeepingDirectoryCheckAsync(source, input, expected, timeLimitMs, memoryLimitKb);
        return (compile, outcome);
    }

    private async Task<(CompileResult Compile, TestCaseOutcome? Outcome, bool DirectoryRemoved)> CompileAndRunKeepingDirectoryCheckAsync(
        string source, string input, string expected, int timeLimitMs = DefaultTimeMs, int memoryLimitKb = DefaultMemoryKb)
    {
        CompileResult compile;
        TestCaseOutcome? outcome = null;
        string path;
        using (var work = WorkDirectory.Create(_root))
        {
            path = work.Path;
            compile = await new GccCompiler(_options, _sandbox).CompileAsync(source, work);
            if (compile.Ok)
            {
                outcome = await new TestCaseRunner(_sandbox, _options)
                    .RunAsync(compile.ExecutablePath!, work.Path, new TestCaseSpec(1, input, expected), timeLimitMs, memoryLimitKb);
            }
        }

        return (compile, outcome, !Directory.Exists(path));
    }
}

public sealed class GccTheoryAttribute : TheoryAttribute
{
    public GccTheoryAttribute()
    {
        if (GccEnvironment.GccPath is null) Skip = "gcc bulunamadı (PROGLAB_GCC ile yol verilebilir).";
    }
}
