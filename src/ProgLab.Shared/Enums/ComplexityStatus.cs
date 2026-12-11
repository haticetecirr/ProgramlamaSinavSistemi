namespace ProgLab.Shared.Enums;

/// <summary>[FİNAL] Karmaşıklık tahmini yapılabildi mi? Değerler değiştirilmemelidir.</summary>
public enum ComplexityStatus : short
{
    Estimated = 1,

    /// <summary>"Belirlenemedi": ölçüm güvenilir değil, eğitmen kararı gerekir.</summary>
    Undetermined = 2
}
