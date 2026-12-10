namespace ProgLab.Server.Data.Entities;

/// <summary>[FİNAL] benchmark_inputs: Karmaşıklık ölçümü için üretilen girdiler; aynı sorudaki herkes aynı girdiyle ölçülür.</summary>
public class BenchmarkInput
{
    public int Id { get; set; }
    public int QuestionId { get; set; }

    /// <summary>Girdi boyutu.</summary>
    public int N { get; set; }

    /// <summary>Rastgele üretici tohumu; aynı tohum aynı girdiyi verir.</summary>
    public int Seed { get; set; }

    public required string InputData { get; set; }
    public DateTimeOffset CreatedAt { get; set; }

    public Question? Question { get; set; }
}
