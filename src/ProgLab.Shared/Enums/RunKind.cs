namespace ProgLab.Shared.Enums;

/// <summary>[FİNAL] Kod çalıştırma türü. Değerler değiştirilmemelidir.</summary>
public enum RunKind : short
{
    /// <summary>Öğrencinin sınav sırasında yaptığı deneme.</summary>
    Trial = 1,

    /// <summary>Teslimdeki resmi değerlendirme; puan bundan hesaplanır.</summary>
    Official = 2
}
