namespace ProgLab.Runner;

/// <summary>Runner ayarları; sunucuda appsettings.json içindeki "Runner" bölümünden gelir.</summary>
public sealed class RunnerOptions
{
    public const string SectionName = "Runner";

    /// <summary>gcc yolu. Tam yol veya PATH'te aranacak ad ("gcc").</summary>
    public string GccPath { get; set; } = "gcc";

    /// <summary>Çalıştırma klasörlerinin kökü; her çalıştırma burada kendi alt klasörünü açar.</summary>
    public string WorkRoot { get; set; } = Path.Combine(AppContext.BaseDirectory, "runs");

    /// <summary>Derleme süre sınırı (tasarım: 10 sn).</summary>
    public int CompileTimeoutMs { get; set; } = 10_000;

    /// <summary>Duvar saati payı: süreç time_limit_ms + bu kadar bekletilir, sonra sonlandırılır.</summary>
    public int WallClockGraceMs { get; set; } = 500;

    /// <summary>stdout'tan okunacak en fazla bayt (tasarım: 1 MB); fazlası RE sayılır.</summary>
    public int MaxOutputBytes { get; set; } = 1024 * 1024;

    /// <summary>[F5] Karmaşıklık ölçümünün soru başına toplam süre bütçesi (tasarım: 5 sn).</summary>
    public int MeasurementBudgetMs { get; set; } = 5_000;

    /// <summary>[F5] Her n için çalıştırma sayısı (tasarım: 3). Süre için en kısası, bellek için medyanı alınır.</summary>
    public int MeasurementRepeats { get; set; } = 3;

    /// <summary>[F5] Ölçümün başladığı n (tasarım: 16); her adımda iki katına çıkar.</summary>
    public int MeasurementStartN { get; set; } = 16;

    /// <summary>[F5] n'in üst sınırı (tasarım: 2²⁴).</summary>
    public int MeasurementMaxN { get; set; } = 1 << 24;

    /// <summary>[F5] Ölçümden önce atılan ısınma çalıştırması (yeni derlenen programı virüs tarayıcısı ilk açılışlarda yavaşlatır).</summary>
    public int MeasurementWarmupRuns { get; set; } = 2;

    /// <summary>[F5] Bir çalışma bu süreden kısaysa (ms) ölçüm gürültüsü görecelidir; o n için tekrar sayısı artırılır.</summary>
    public int FastRunThresholdMs { get; set; } = 60;

    /// <summary>[F5] Hızlı çalışmalarda tekrar sayısı.</summary>
    public int FastRunRepeats { get; set; } = 5;

    /// <summary>[F5] Üretilen tek bir ölçüm girdisinin en büyük boyutu; aşılacaksa n büyütülmez.</summary>
    public int MaxBenchmarkInputBytes { get; set; } = 16 * 1024 * 1024;

    /// <summary>
    /// [F6] Kod sorusu puanının varsayılan dağılımı (yüzde, toplamı 100): testler / zaman karmaşıklığı / bellek karmaşıklığı.
    /// Karar K1: 70 / 15 / 15. Soruda özel ağırlık girilmişse o kullanılır (coding_specs).
    /// </summary>
    public short DefaultTestWeightPct { get; set; } = 70;

    public short DefaultTimeWeightPct { get; set; } = 15;

    public short DefaultSpaceWeightPct { get; set; } = 15;

    /// <summary>Bu süreden uzun süren bir ölçüm çalışması tekrarlanmaz (gürültü süreye göre önemsiz).</summary>
    public int SlowRunThresholdMs { get; set; } = 400;

    /// <summary>Aynı anda çalışan derleme/test işi; 0 ise max(1, çekirdek − 2).</summary>
    public int MaxParallelJobs { get; set; }

    public int EffectiveParallelJobs =>
        MaxParallelJobs > 0 ? MaxParallelJobs : Math.Max(1, Environment.ProcessorCount - 2);
}
