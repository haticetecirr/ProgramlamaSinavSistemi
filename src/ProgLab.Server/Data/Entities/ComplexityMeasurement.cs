namespace ProgLab.Server.Data.Entities;

/// <summary>[FİNAL] complexity_measurements: Karmaşıklık tahmini için ham ölçüm (bir n değeri, bir tekrar).</summary>
public class ComplexityMeasurement
{
    public long Id { get; set; }
    public long CodeRunId { get; set; }
    public int BenchmarkInputId { get; set; }
    public int N { get; set; }
    public short RepeatNo { get; set; }
    public decimal? ExecTimeMs { get; set; }

    /// <summary>Boş girdideki taban bellek çıkarılmış tepe bellek.</summary>
    public int? PeakMemoryKb { get; set; }

    public bool TimedOut { get; set; }

    public CodeRun? CodeRun { get; set; }
    public BenchmarkInput? BenchmarkInput { get; set; }
}
