namespace ProgLab.Shared.Enums;

/// <summary>[FİNAL] Kod çalıştırma kuyruğundaki durum. Değerler değiştirilmemelidir.</summary>
public enum RunStatus : short
{
    Queued = 1,
    Running = 2,
    Done = 3,
    Failed = 4
}
