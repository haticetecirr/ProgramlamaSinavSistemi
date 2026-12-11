using System.Diagnostics;
using System.Text;
using ProgLab.Runner.Execution;

namespace ProgLab.Runner.Complexity;

/// <summary>[F5] Bir ölçüm girdisi. Sunucu bunları benchmark_inputs'ta saklar; aynı sorudaki herkes aynı girdiyle ölçülür.</summary>
public sealed record BenchmarkInputData(int N, int Seed, string Input);

/// <summary>[F5] Bir çalıştırmanın ham ölçümü (complexity_measurements satırı). Bellek taban çıkarılmadan saklanır.</summary>
public sealed record BenchmarkSample(int N, short RepeatNo, double? ExecTimeMs, long? PeakMemoryKb, bool TimedOut, bool Failed);

/// <summary>[F5] Ölçüm sonucu. <see cref="StopReason"/> raporlarda "neden daha büyük n denenmedi" sorusunu yanıtlar.</summary>
/// <param name="ReachedSizeLimit">
/// [F7] Ölçüm n üst sınırına veya girdi boyutu sınırına kadar sürdü mü? Süre bütçesi erken biterse (ör. bilgisayar yüklüyken)
/// yalnızca küçük n'ler ölçülür; o zaman O(n) bir program da sabit görünebilir.
/// </param>
public sealed record BenchmarkResult(IReadOnlyList<BenchmarkInputData> Inputs, IReadOnlyList<BenchmarkSample> Samples, string StopReason,
    bool ReachedSizeLimit = false)
{
    /// <summary>
    /// Her n için tekrarların en kısa süresi (yalnızca hepsi başarılı olan n'ler). Tasarım medyan diyordu; kalibrasyonda
    /// aynı programın aynı girdideki süresi, işlemci frekansı ve süreç başlatma maliyeti yüzünden %50'ye kadar dalgalandı. Gürültü süreyi yalnızca
    /// uzatır, kısaltmaz; bu yüzden süre için en küçük değer gerçek süreye en yakın olandır. Bellek için medyan kullanılır.
    /// </summary>
    public IReadOnlyList<ComplexityPoint> TimePoints => Points(s => s.ExecTimeMs, values => values.Min());

    /// <summary>Her n için medyan tepe bellek, en küçük n'in belleği (taban) çıkarılmış (tasarım 16.2 madde 4).</summary>
    public IReadOnlyList<ComplexityPoint> MemoryPoints
    {
        get
        {
            var raw = Points(s => s.PeakMemoryKb, Median);
            if (raw.Count == 0) return raw;
            var baseline = raw[0].Value;
            return raw.Select(p => p with { Value = Math.Max(0, p.Value - baseline) }).ToList();
        }
    }

    /// <summary>Taban bellek (KB): çalışma zamanı kütüphanesinin sabit belleği.</summary>
    public double? BaselineMemoryKb => Points(s => s.PeakMemoryKb, Median) is { Count: > 0 } p ? p[0].Value : null;

    private List<ComplexityPoint> Points(Func<BenchmarkSample, double?> value, Func<IEnumerable<double>, double> combine) => Samples
        .GroupBy(s => s.N)
        .Where(g => g.All(s => !s.TimedOut && !s.Failed && value(s) is not null))
        .OrderBy(g => g.Key)
        .Select(g => new ComplexityPoint(g.Key, combine(g.Select(s => value(s)!.Value))))
        .ToList();

    public static double Median(IEnumerable<double> values)
    {
        var sorted = values.OrderBy(v => v).ToArray();
        var mid = sorted.Length / 2;
        return sorted.Length % 2 == 1 ? sorted[mid] : (sorted[mid - 1] + sorted[mid]) / 2;
    }
}

/// <summary>
/// [F5] Tasarım 16.2 ve 16.4: programı n = 16, 32, 64… girdileriyle, her n için birkaç kez çalıştırır; süre ve tepe
/// belleği ölçer. Bütçe dolunca, bir çalışma süre sınırını aşınca, program hata verince, girdi boyut sınırına veya
/// n üst sınırına gelince durur. Çağıran, ölçümün tek başına çalışmasını sağlamalıdır (ConcurrencyGate.EnterMeasurementAsync).
/// </summary>
public sealed class BenchmarkRunner(IProcessSandbox sandbox, RunnerOptions options)
{
    public async Task<BenchmarkResult> MeasureAsync(
        string executablePath,
        string workingDirectory,
        InputFormat format,
        int timeLimitMs,
        int memoryLimitKb,
        Func<int, CancellationToken, Task<BenchmarkInputData>>? inputSource = null,
        CancellationToken cancellationToken = default)
    {
        inputSource ??= (n, _) => Task.FromResult(new BenchmarkInputData(n, InputGenerator.SeedFor(n), InputGenerator.Generate(format, n, InputGenerator.SeedFor(n))));
        var budget = Stopwatch.StartNew();
        var inputs = new List<BenchmarkInputData>();
        var samples = new List<BenchmarkSample>();
        var extraPath = Path.GetDirectoryName(ExecutableLocator.Find(options.GccPath));
        double? previousMedian = null;
        var n = options.MeasurementStartN;
        string stop;
        var reachedSizeLimit = false;

        while (true)
        {
            if (n > options.MeasurementMaxN)
            {
                stop = "n üst sınırına ulaşıldı";
                reachedSizeLimit = true;
                break;
            }

            var inputBytes = InputGenerator.EstimateBytes(format, n);
            if (inputBytes > options.MaxBenchmarkInputBytes)
            {
                stop = "girdi boyutu sınırına ulaşıldı";
                reachedSizeLimit = true;
                break;
            }

            var input = await inputSource(n, cancellationToken);
            inputs.Add(input);
            var stdin = Encoding.UTF8.GetBytes(input.Input);
            // Girdi borudan değil dosyadan verilir: boru aktarımının zamanlaması ölçülen süreyi her seferinde farklı uzatıyordu.
            var inputFile = Path.Combine(workingDirectory, InputFileName);
            await File.WriteAllBytesAsync(inputFile, stdin, cancellationToken);

            // Sıralama gibi programlar girdiyle orantılı çıktı üretir; ölçümde çıktı sınırı buna göre genişletilir.
            var limits = new ExecutionLimits(timeLimitMs, memoryLimitKb, MaxProcesses: 1,
                (int)Math.Min(int.MaxValue, Math.Max(options.MaxOutputBytes, stdin.LongLength * 2 + 64 * 1024)), options.WallClockGraceMs,
                PreferPerformanceCores: true);

            if (inputs.Count == 1)
            {
                await WarmUpAsync(executablePath, workingDirectory, inputFile, limits, extraPath, cancellationToken);
            }

            var times = new List<double>();
            var broken = false;
            for (short repeat = 1; repeat <= RepeatsFor(times); repeat++)
            {
                var result = await sandbox.RunAsync(new SandboxRequest(executablePath, [], workingDirectory, [], extraPath, inputFile), limits, cancellationToken);
                var failed = !result.TimedOut && (result.MemoryLimitExceeded || result.OutputLimitExceeded || result.ExitCode != 0);
                // İşlemci süresi (varsa) duvar saatinden kararlıdır: bilgisayardaki başka işler ve boru beklemesi sayılmaz.
                var time = result.CpuTimeMs ?? result.ElapsedMs;
                samples.Add(new BenchmarkSample(n, repeat, result.TimedOut ? null : time, result.PeakMemoryKb, result.TimedOut, failed));
                if (result.TimedOut || failed)
                {
                    broken = true;
                    break;
                }

                times.Add(time);
            }

            if (broken)
            {
                stop = samples[^1].TimedOut ? "süre sınırı aşıldı" : "program hata verdi veya sınırı aştı";
                break;
            }

            // Bir sonraki n'in süresi büyüme oranından tahmin edilir; bütçeyi aşacaksa denenmez.
            var median = BenchmarkResult.Median(times);
            var growth = previousMedian is > 0 ? Math.Max(2, median / previousMedian.Value) : 2;
            previousMedian = median;
            var single = median * growth;
            var predicted = single * (single >= options.SlowRunThresholdMs ? 1 : options.MeasurementRepeats);
            if (budget.ElapsedMilliseconds + predicted > options.MeasurementBudgetMs)
            {
                stop = "süre bütçesi doldu";
                break;
            }

            if (n > int.MaxValue / 2)
            {
                stop = "n üst sınırına ulaşıldı";
                reachedSizeLimit = true;
                break;
            }

            n *= 2;
        }

        return new BenchmarkResult(inputs, samples, stop, reachedSizeLimit);
    }

    /// <summary>
    /// Hızlı çalışmalarda (gürültü görece büyük) tekrar sayısı artırılır. Çok yavaş bir çalışmada (≥ SlowRunThresholdMs)
    /// gürültü süreye göre önemsizdir; tek ölçüm yeter ve bütçe bir büyük n daha ölçmeye kalır (O(n²) programlar için gerekli).
    /// </summary>
    private int RepeatsFor(List<double> times)
    {
        if (times.Count >= 1 && times[0] >= options.SlowRunThresholdMs) return 1;
        return times.Count >= options.MeasurementRepeats && BenchmarkResult.Median(times) < options.FastRunThresholdMs
            ? Math.Max(options.MeasurementRepeats, options.FastRunRepeats)
            : options.MeasurementRepeats;
    }

    private const string InputFileName = "benchmark_input.txt";

    private async Task WarmUpAsync(string executablePath, string workingDirectory, string inputFile, ExecutionLimits limits, string? extraPath, CancellationToken ct)
    {
        for (var i = 0; i < options.MeasurementWarmupRuns; i++)
        {
            await sandbox.RunAsync(new SandboxRequest(executablePath, [], workingDirectory, [], extraPath, inputFile), limits, ct);
        }
    }
}
