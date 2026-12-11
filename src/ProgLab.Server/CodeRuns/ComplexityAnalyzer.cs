using System.Text.Json;
using ProgLab.Runner.Complexity;
using ProgLab.Runner.Sandbox;
using ProgLab.Shared.Enums;

namespace ProgLab.Server.CodeRuns;

/// <summary>[F5] Bir ölçümün sonucu: ham ölçümler ve zaman/bellek tahminleri.</summary>
public sealed record ComplexityOutcome(BenchmarkResult Benchmark, ComplexityEstimate Time, ComplexityEstimate Space);

/// <summary>
/// [F5] Tasarım 16: derlenmiş programın karmaşıklığını ölçer ve tahmin eder. Ölçüm, süreleri bozulmasın diye
/// <see cref="ConcurrencyGate.EnterMeasurementAsync"/> ile tek başına yapılır. Çağıran hiçbir iş yuvası tutmamalıdır;
/// aksi halde ölçüm, çağıranın bırakmayacağı yuvayı sonsuza dek bekler.
/// </summary>
public sealed class ComplexityAnalyzer(BenchmarkRunner runner, ConcurrencyGate gate, ILogger<ComplexityAnalyzer> logger)
{
    /// <summary>Kullanıcıya gösterilen not (Tasarım 16.1).</summary>
    public const string EstimateNote = "Karmaşıklık ölçüme dayalı tahmindir.";

    /// <summary>
    /// Ölçer ve tahmin eder. Sorunun girdi biçimi okunamazsa ölçüm yapılmaz ve boş döner (soru kaydedilirken
    /// doğrulandığı için normalde olmaz). <paramref name="inputSource"/> verilmezse girdiler üretilir, saklanmaz.
    /// </summary>
    public async Task<ComplexityOutcome?> MeasureAsync(
        string executablePath,
        string workingDirectory,
        string inputFormatJson,
        int timeLimitMs,
        int memoryLimitKb,
        Func<int, CancellationToken, Task<BenchmarkInputData>>? inputSource,
        CancellationToken ct)
    {
        InputFormat format;
        try
        {
            format = InputFormat.Parse(inputFormatJson);
        }
        catch (Exception e) when (e is FormatException or JsonException or KeyNotFoundException or InvalidOperationException)
        {
            logger.LogWarning(e, "Girdi biçimi okunamadı, karmaşıklık ölçülmedi: {InputFormat}", inputFormatJson);
            return null;
        }

        BenchmarkResult result;
        using (await gate.EnterMeasurementAsync(ct))
        {
            result = await runner.MeasureAsync(executablePath, workingDirectory, format, timeLimitMs, memoryLimitKb, inputSource, ct);
        }

        var (time, space) = ComplexityEstimator.Estimate(result);
        return new ComplexityOutcome(result, time, space);
    }

    /// <summary>
    /// Tasarım 16.6: ölçülen sınıf beklenenle aynı veya daha iyiyse uyumlu. Belirlenemediyse boş (eğitmen kararı).
    /// <para>
    /// [F9] O(n) ile O(n log n) aynı aile sayılır: ekran kontrolünde aynı O(n) çözüm bir ölçümde O(n log n) çıktı.
    /// Tekrarlı ölçümde (8'er kez, "n tamsayı" girdisi) O(n) çözümün birim maliyet artışı −%4,5…+%6,3, O(n log n)
    /// birleştirme sıralamasınınki %0,2…%6,7 çıktı: dağılımlar üst üste biniyor, çünkü sayıları okumak (scanf)
    /// log n farkından çok daha pahalı. Ölçümün ayıramadığı farkla öğrenci cezalandırılmaz; ayrım gerekirse eğitmen karar verir.
    /// </para>
    /// </summary>
    public static bool? Matches(ComplexityEstimate estimate, ComplexityClass expected) =>
        estimate is { Status: ComplexityStatus.Estimated, Class: { } measured } ? Matches(measured, expected) : null;

    /// <summary>Ölçülen sınıf beklenenle uyumlu mu (bkz. <see cref="Matches(ComplexityEstimate, ComplexityClass)"/>).</summary>
    public static bool Matches(ComplexityClass measured, ComplexityClass expected) =>
        measured <= expected || (measured == ComplexityClass.Linearithmic && expected == ComplexityClass.Linear);

    /// <summary>R², numeric(5,4) sütununa sığacak biçimde [0, 1] aralığına alınır ve yuvarlanır.</summary>
    public static decimal? R2(ComplexityEstimate estimate) =>
        estimate.R2 is { } r2 && double.IsFinite(r2) ? Math.Round((decimal)Math.Clamp(r2, 0, 1), 4) : null;
}
