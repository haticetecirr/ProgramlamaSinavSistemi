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

    /// <summary>Aynı anda çalışan derleme/test işi; 0 ise max(1, çekirdek − 2).</summary>
    public int MaxParallelJobs { get; set; }

    public int EffectiveParallelJobs =>
        MaxParallelJobs > 0 ? MaxParallelJobs : Math.Max(1, Environment.ProcessorCount - 2);
}
