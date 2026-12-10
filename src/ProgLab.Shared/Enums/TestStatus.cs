namespace ProgLab.Shared.Enums;

/// <summary>[FİNAL] Bir test case'in sonucu. Değerler değiştirilmemelidir.</summary>
public enum TestStatus : short
{
    /// <summary>Doğru çıktı.</summary>
    Ok = 1,

    /// <summary>Yanlış çıktı (Wrong Answer).</summary>
    WrongAnswer = 2,

    /// <summary>Süre aşımı (Time Limit Exceeded).</summary>
    TimeLimitExceeded = 3,

    /// <summary>Bellek aşımı (Memory Limit Exceeded).</summary>
    MemoryLimitExceeded = 4,

    /// <summary>Çalışma hatası (Runtime Error).</summary>
    RuntimeError = 5
}
