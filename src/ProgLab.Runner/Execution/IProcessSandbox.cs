namespace ProgLab.Runner.Execution;

/// <summary>Çalıştırılacak program. Ortam değişkenleri devralınmaz; yalnızca en gerekli olanlar verilir.</summary>
/// <param name="ExtraPathDirectory">PATH'e eklenecek tek klasör (gcc'nin kendi bin klasörü gibi).</param>
public sealed record SandboxRequest(
    string ExecutablePath,
    IReadOnlyList<string> Arguments,
    string WorkingDirectory,
    byte[] StandardInput,
    string? ExtraPathDirectory = null);

/// <param name="TimeLimitMs">Süre sınırı. Süreç TimeLimitMs + WallClockGraceMs sonunda sonlandırılır.</param>
/// <param name="MemoryLimitKb">Süreç başına bellek sınırı.</param>
/// <param name="MaxProcesses">Aynı anda yaşayabilecek süreç sayısı (öğrenci programı için 1).</param>
public sealed record ExecutionLimits(int TimeLimitMs, int MemoryLimitKb, int MaxProcesses = 1, int MaxOutputBytes = 1024 * 1024, int WallClockGraceMs = 500)
{
    public const int MaxErrorBytes = 64 * 1024;
}

/// <summary>Bir çalıştırmanın ham sonucu; durum sınıflandırması <see cref="Testing.TestCaseRunner"/>'dadır.</summary>
public sealed record ExecutionResult(
    int ExitCode,
    byte[] StandardOutput,
    byte[] StandardError,
    double ElapsedMs,
    long? PeakMemoryKb,
    bool TimedOut,
    bool MemoryLimitExceeded,
    bool OutputLimitExceeded);

/// <summary>
/// Programı ayrı bir süreçte, süre/bellek/süreç sayısı/çıktı sınırlarıyla çalıştırır (Tasarım 15.6).
/// Windows'ta Job Object, Linux/macOS'ta rlimit + izleme kullanılır.
/// </summary>
public interface IProcessSandbox
{
    Task<ExecutionResult> RunAsync(SandboxRequest request, ExecutionLimits limits, CancellationToken cancellationToken = default);
}

public static class ProcessSandbox
{
    /// <summary>İşletim sistemine uygun sandbox'ı seçer.</summary>
    public static IProcessSandbox ForCurrentPlatform() =>
        OperatingSystem.IsWindows() ? new WindowsJobSandbox() : new PosixRlimitSandbox();
}
