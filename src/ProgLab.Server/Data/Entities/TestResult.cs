using ProgLab.Shared.Enums;

namespace ProgLab.Server.Data.Entities;

/// <summary>[FİNAL] test_results: Bir çalıştırmada bir test case'in sonucu.</summary>
public class TestResult
{
    public long Id { get; set; }
    public long CodeRunId { get; set; }
    public int TestCaseId { get; set; }
    public TestStatus Status { get; set; }
    public decimal? ExecTimeMs { get; set; }
    public int? PeakMemoryKb { get; set; }

    /// <summary>Programın çıktısının ilk 4 KB'ı.</summary>
    public string? ActualOutput { get; set; }

    public CodeRun? CodeRun { get; set; }
    public TestCase? TestCase { get; set; }
}
