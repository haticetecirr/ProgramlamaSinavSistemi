namespace ProgLab.Server.Data.Entities;

/// <summary>[FİNAL] test_cases: Kod sorusunun girdi/beklenen çıktı çiftleri.</summary>
public class TestCase
{
    public int Id { get; set; }
    public int QuestionId { get; set; }
    public short OrderNo { get; set; }

    /// <summary>Programa stdin olarak verilir.</summary>
    public required string InputData { get; set; }

    /// <summary>stdout ile karşılaştırılır.</summary>
    public required string ExpectedOutput { get; set; }

    /// <summary>Gizli testin girdisi ve çıktısı öğrenciye hiç gönderilmez.</summary>
    public bool IsHidden { get; set; }

    public decimal Weight { get; set; } = 1;

    public Question? Question { get; set; }
}
