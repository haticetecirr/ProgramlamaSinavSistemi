namespace ProgLab.Runner.Execution;

/// <summary>Çalıştırılacak program. Ortam değişkenleri devralınmaz; yalnızca en gerekli olanlar verilir.</summary>
/// <param name="ExtraPathDirectory">PATH'e eklenecek tek klasör (gcc'nin kendi bin klasörü gibi).</param>
/// <param name="StandardInputFile">
/// [F5] Verilirse standart girdi bu dosyadan okunur (<paramref name="StandardInput"/> yok sayılır). Karmaşıklık ölçümünde
/// kullanılır: borudan aktarımda süre, iki sürecin zamanlamasına göre dalgalanır; dosyadan okuma her seferinde aynıdır.
/// </param>
public sealed record SandboxRequest(
    string ExecutablePath,
    IReadOnlyList<string> Arguments,
    string WorkingDirectory,
    byte[] StandardInput,
    string? ExtraPathDirectory = null,
    string? StandardInputFile = null);

/// <param name="TimeLimitMs">Süre sınırı. Süreç TimeLimitMs + WallClockGraceMs sonunda sonlandırılır.</param>
/// <param name="MemoryLimitKb">Süreç başına bellek sınırı.</param>
/// <param name="MaxProcesses">Aynı anda yaşayabilecek süreç sayısı (öğrenci programı için 1).</param>
/// <param name="PreferPerformanceCores">
/// [F5] Karmaşıklık ölçümü: karma (performans + verimlilik çekirdekli) işlemcilerde program yalnızca en hızlı çekirdek
/// türünde çalıştırılır. Aksi halde aynı girdi, hangi çekirdeğe düştüğüne göre ~2 kat farklı sürede biter.
/// </param>
public sealed record ExecutionLimits(int TimeLimitMs, int MemoryLimitKb, int MaxProcesses = 1, int MaxOutputBytes = 1024 * 1024, int WallClockGraceMs = 500,
    bool PreferPerformanceCores = false)
{
    public const int MaxErrorBytes = 64 * 1024;
}

/// <summary>Bir çalıştırmanın ham sonucu; durum sınıflandırması <see cref="Testing.TestCaseRunner"/>'dadır.</summary>
/// <param name="CpuTimeMs">
/// [F5] Programın harcadığı işlemci süresi (Windows: işlemci döngü sayacından). Duvar saatinden farklı olarak
/// beklemeyi ve başka işlerin araya girmesini saymaz; karmaşıklık ölçümünde kullanılır. Ölçülemezse boş.
/// </param>
public sealed record ExecutionResult(
    int ExitCode,
    byte[] StandardOutput,
    byte[] StandardError,
    double ElapsedMs,
    long? PeakMemoryKb,
    bool TimedOut,
    bool MemoryLimitExceeded,
    bool OutputLimitExceeded,
    double? CpuTimeMs = null);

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
