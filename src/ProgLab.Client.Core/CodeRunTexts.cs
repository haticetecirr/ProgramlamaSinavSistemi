using ProgLab.Shared.Enums;

namespace ProgLab.Client.Core;

/// <summary>[FİNAL] Kod çalıştırma sonuçlarının iki uygulamada da aynı görünen Türkçe adları.</summary>
public static class CodeRunTexts
{
    public static string StatusLabel(TestStatus status) => status switch
    {
        TestStatus.Ok => "OK",
        TestStatus.WrongAnswer => "Yanlış çıktı (WA)",
        TestStatus.TimeLimitExceeded => "Süre aşımı (TLE)",
        TestStatus.MemoryLimitExceeded => "Bellek aşımı (MLE)",
        TestStatus.RuntimeError => "Çalışma hatası (RE)",
        _ => status.ToString()
    };

    /// <summary>[F5] Tasarım 16.1: karmaşıklık her gösterildiği yerde bu notla birlikte gösterilir.</summary>
    public const string ComplexityNote = "Karmaşıklık ölçüme dayalı tahmindir.";

    public static string ComplexityLabel(ComplexityClass value) => value switch
    {
        ComplexityClass.Constant => "O(1)",
        ComplexityClass.Logarithmic => "O(log n)",
        ComplexityClass.Linear => "O(n)",
        ComplexityClass.Linearithmic => "O(n log n)",
        ComplexityClass.Quadratic => "O(n²)",
        ComplexityClass.Cubic => "O(n³)",
        ComplexityClass.Exponential => "O(2ⁿ)",
        _ => value.ToString()
    };

    /// <summary>Tahmin edilen sınıf veya "Belirlenemedi".</summary>
    public static string ComplexityEstimate(ComplexityStatus status, ComplexityClass? value) =>
        status == ComplexityStatus.Estimated && value is { } c ? ComplexityLabel(c) : "Belirlenemedi";

    public static string SeverityLabel(DiagnosticSeverity severity) => severity == DiagnosticSeverity.Error ? "Hata" : "Uyarı";

    /// <summary>"Hata — Satır 3, sütun 5: mesaj" biçimi; konum yoksa yalnızca mesaj.</summary>
    public static string Diagnostic(DiagnosticSeverity severity, int? line, int? column, string message)
    {
        var where = line is null ? "" : column is null ? $" — Satır {line}" : $" — Satır {line}, sütun {column}";
        return $"{SeverityLabel(severity)}{where}: {message}";
    }
}
