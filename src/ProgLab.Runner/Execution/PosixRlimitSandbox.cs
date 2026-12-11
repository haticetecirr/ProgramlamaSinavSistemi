using System.Diagnostics;
using System.Runtime.Versioning;

namespace ProgLab.Runner.Execution;

/// <summary>
/// Linux/macOS: program "/bin/sh -c 'ulimit …; exec program'" ile başlatılır; böylece sınırlar
/// (RLIMIT_AS bellek, RLIMIT_CPU süre, RLIMIT_NPROC süreç, RLIMIT_FSIZE dosya boyutu) programın kendisine uygulanır.
/// Ek olarak bellek 10 ms'de bir izlenir ve sınır aşılırsa süreç sonlandırılır; macOS RLIMIT_AS'i
/// güvenilir uygulamadığı için orada asıl koruma bu izlemedir (Tasarım 15.6).
/// </summary>
[UnsupportedOSPlatform("windows")]
public sealed class PosixRlimitSandbox : IProcessSandbox
{
    // Bir ulimit desteklenmiyorsa (ör. macOS'ta -v) hata verip durmak yerine diğer sınırlarla devam edilir.
    private const string Script =
        "ulimit -v \"$1\" 2>/dev/null; ulimit -t \"$2\" 2>/dev/null; ulimit -f 1024 2>/dev/null; " +
        "ulimit -u \"$3\" 2>/dev/null || ulimit -p \"$3\" 2>/dev/null; shift 3; exec \"$@\"";

    /// <summary>CPU süre sınırı (RLIMIT_CPU) aşılınca çekirdek SIGXCPU (24) gönderir; çıkış kodu 128 + 24 olur.</summary>
    private const int SigXcpuExitCode = 128 + 24;

    public async Task<ExecutionResult> RunAsync(SandboxRequest request, ExecutionLimits limits, CancellationToken cancellationToken = default)
    {
        var cpuSeconds = (limits.TimeLimitMs + limits.WallClockGraceMs + 999) / 1000;
        var info = new ProcessStartInfo("/bin/sh")
        {
            WorkingDirectory = request.WorkingDirectory,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        info.ArgumentList.Add("-c");
        info.ArgumentList.Add(Script);
        info.ArgumentList.Add("sandbox");
        // Adres alanı sınırı bellek sınırından geniş tutulur: malloc hemen NULL dönerse program çöker ve bu
        // bellek aşımı olarak ayırt edilemez. Böylece program belleği gerçekten kullanır, izleme onu sınırda yakalar (MLE).
        info.ArgumentList.Add(((long)limits.MemoryLimitKb * 4 + 256 * 1024).ToString());
        info.ArgumentList.Add(cpuSeconds.ToString());
        // RLIMIT_NPROC kullanıcının tüm süreçlerini sayar; programın yeni süreç açamaması için mevcut sayının üstüne çıkılmaz.
        info.ArgumentList.Add(limits.MaxProcesses <= 1 ? "1" : "4096");
        info.ArgumentList.Add(request.ExecutablePath);
        foreach (var argument in request.Arguments) info.ArgumentList.Add(argument);

        // Sunucunun ortam değişkenleri programa geçmez.
        info.Environment.Clear();
        info.Environment["PATH"] = (request.ExtraPathDirectory is null ? "" : request.ExtraPathDirectory + ":") + "/usr/bin:/bin";
        info.Environment["TMPDIR"] = request.WorkingDirectory;
        info.Environment["LANG"] = "C";

        using var process = Process.Start(info) ?? throw new InvalidOperationException("Süreç başlatılamadı.");
        var stopwatch = Stopwatch.StartNew();

        var outputExceeded = false;
        var memoryExceeded = false;
        long peakKb = 0;

        var stdinBytes = request.StandardInputFile is { } inputFile ? await File.ReadAllBytesAsync(inputFile, cancellationToken) : request.StandardInput;
        var writer = BoundedReader.WriteAndCloseAsync(process.StandardInput.BaseStream, stdinBytes);
        var outReader = BoundedReader.ReadAsync(process.StandardOutput.BaseStream, limits.MaxOutputBytes, () =>
        {
            outputExceeded = true;
            Kill(process);
        });
        var errReader = BoundedReader.ReadAsync(process.StandardError.BaseStream, ExecutionLimits.MaxErrorBytes, null);

        using var wallClock = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        wallClock.CancelAfter(limits.TimeLimitMs + limits.WallClockGraceMs);
        var exitTask = process.WaitForExitAsync(wallClock.Token);

        while (!exitTask.IsCompleted)
        {
            try
            {
                process.Refresh();
                var currentKb = process.WorkingSet64 / 1024;
                peakKb = Math.Max(peakKb, currentKb);
                if (currentKb > limits.MemoryLimitKb)
                {
                    memoryExceeded = true;
                    Kill(process);
                }
            }
            catch (InvalidOperationException)
            {
                // Süreç tam bu anda bitti.
            }

            await Task.WhenAny(exitTask, Task.Delay(10, CancellationToken.None)).ConfigureAwait(false);
        }

        var timedOut = false;
        try
        {
            await exitTask.ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            timedOut = !cancellationToken.IsCancellationRequested;
            Kill(process);
            await process.WaitForExitAsync(CancellationToken.None).ConfigureAwait(false);
        }

        stopwatch.Stop();
        await Task.WhenAll(writer, outReader, errReader).WaitAsync(TimeSpan.FromSeconds(5), CancellationToken.None).ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();

        // Linux'ta Linux çekirdeğinin tuttuğu gerçek tepe değer (VmHWM) süreç bitince okunamaz; izlenen en yüksek değer kullanılır.
        // RLIMIT_AS aşımında malloc NULL döner ve program çoğunlukla çöker; 128 + SIGSEGV/SIGABRT ile birlikte yüksek bellek MLE sayılır.
        var exitCode = process.ExitCode;
        var stderr = errReader.Result;
        if (!memoryExceeded && exitCode != 0 && peakKb > limits.MemoryLimitKb * 0.8)
        {
            memoryExceeded = true;
        }

        return new ExecutionResult(exitCode, outReader.Result, stderr, stopwatch.Elapsed.TotalMilliseconds, peakKb > 0 ? peakKb : null,
            timedOut || exitCode == SigXcpuExitCode || stopwatch.Elapsed.TotalMilliseconds > limits.TimeLimitMs,
            memoryExceeded, outputExceeded);
    }

    private static void Kill(Process process)
    {
        try
        {
            process.Kill(entireProcessTree: true);
        }
        catch (InvalidOperationException)
        {
        }
    }
}
