using ProgLab.Shared.Enums;

namespace ProgLab.Server.Data.Entities;

/// <summary>[FİNAL] coding_specs: Kod sorusunun çalışma ayarları. questions ile 1:1, yalnızca kod soruları için.</summary>
public class CodingSpec
{
    public int QuestionId { get; set; }

    /// <summary>Öğrenciye verilen başlangıç kodu.</summary>
    public string? StarterCode { get; set; }

    /// <summary>Karmaşıklık ölçümünde girdi üretme şablonu (JSON), ör. {"template":"NIntegers",...}.</summary>
    public required string InputFormat { get; set; }

    public ComplexityClass ExpectedTimeComplexity { get; set; }
    public ComplexityClass ExpectedSpaceComplexity { get; set; }

    /// <summary>Test case başına süre sınırı.</summary>
    public int TimeLimitMs { get; set; } = 2000;

    /// <summary>Bellek sınırı; varsayılan 256 MB.</summary>
    public int MemoryLimitKb { get; set; } = 262144;

    /// <summary>Puan ağırlıkları (yüzde). Üçü de boşsa sunucu varsayılanları kullanılır; doluysa toplamları 100'dür.</summary>
    public short? TestWeightPct { get; set; }
    public short? TimeComplexityWeightPct { get; set; }
    public short? SpaceComplexityWeightPct { get; set; }

    public Question? Question { get; set; }
}
