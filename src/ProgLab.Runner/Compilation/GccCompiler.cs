using System.Text;
using ProgLab.Runner.Execution;
using ProgLab.Runner.Sandbox;

namespace ProgLab.Runner.Compilation;

public sealed record CompileResult(bool Ok, bool TimedOut, string CompilerOutput, IReadOnlyList<CompilerDiagnostic> Diagnostics, string? ExecutablePath);

/// <summary>
/// Kodu sabit bayraklarla derler: gcc -std=c11 -O2 -Wall main.c -o prog -lm (Tasarım 15.3, adım 3).
/// gcc de sandbox içinde çalışır (10 sn, 1 GB, en fazla 8 alt süreç: cc1, as, ld…).
/// </summary>
public sealed class GccCompiler(RunnerOptions options, IProcessSandbox sandbox)
{
    public const string SourceFileName = "main.c";
    public const string ExecutableBaseName = "prog";

    private static readonly string[] FixedArguments = ["-std=c11", "-O2", "-Wall", SourceFileName, "-o", ExecutableBaseName, "-lm"];

    public static string ExecutableFileName => OperatingSystem.IsWindows() ? ExecutableBaseName + ".exe" : ExecutableBaseName;

    public async Task<CompileResult> CompileAsync(string source, WorkDirectory workDirectory, CancellationToken cancellationToken = default)
    {
        var gcc = ExecutableLocator.Find(options.GccPath)
            ?? throw new InvalidOperationException($"gcc bulunamadı: '{options.GccPath}'. Runner:GccPath ayarını kontrol edin.");

        await File.WriteAllTextAsync(workDirectory.PathOf(SourceFileName), source, new UTF8Encoding(false), cancellationToken);

        var request = new SandboxRequest(gcc, FixedArguments, workDirectory.Path, StandardInput: [], ExtraPathDirectory: Path.GetDirectoryName(gcc));
        var limits = new ExecutionLimits(TimeLimitMs: options.CompileTimeoutMs, MemoryLimitKb: 1024 * 1024, MaxProcesses: 8,
            MaxOutputBytes: options.MaxOutputBytes, WallClockGraceMs: 0);
        var run = await sandbox.RunAsync(request, limits, cancellationToken);

        // gcc mesajları stderr'e yazar; çalışma klasörünün tam yolu öğrenciye gösterilmez.
        var output = (Encoding.UTF8.GetString(run.StandardError) + Encoding.UTF8.GetString(run.StandardOutput))
            .Replace(workDirectory.Path + Path.DirectorySeparatorChar, "");
        var diagnostics = DiagnosticParser.Parse(output);
        var executable = workDirectory.PathOf(ExecutableFileName);
        var ok = !run.TimedOut && run.ExitCode == 0 && File.Exists(executable);

        if (run.TimedOut)
        {
            output += $"\nDerleme {options.CompileTimeoutMs / 1000} saniyede bitmedi.";
        }

        return new CompileResult(ok, run.TimedOut, output.Trim(), diagnostics, ok ? executable : null);
    }
}
