using ProgLab.Shared.Enums;

namespace ProgLab.Server.Data.Entities;

/// <summary>[FİNAL] complexity_results: Bir çalıştırmanın zaman ve bellek karmaşıklığı tahmini.</summary>
public class ComplexityResult
{
    public long CodeRunId { get; set; }

    public ComplexityClass? TimeClass { get; set; }
    public decimal? TimeFitR2 { get; set; }
    public ComplexityStatus TimeStatus { get; set; }
    public bool? TimeMatches { get; set; }

    public ComplexityClass? SpaceClass { get; set; }
    public decimal? SpaceFitR2 { get; set; }
    public ComplexityStatus SpaceStatus { get; set; }
    public bool? SpaceMatches { get; set; }

    /// <summary>"Belirlenemedi" durumunda eğitmenin kararı: uyumlu sayılsın mı?</summary>
    public bool? InstructorTimeDecision { get; set; }
    public bool? InstructorSpaceDecision { get; set; }
    public int? DecidedBy { get; set; }

    public CodeRun? CodeRun { get; set; }
    public User? Decider { get; set; }
}
