using ProgLab.Shared.Enums;

namespace ProgLab.Server.Data.Entities;

/// <summary>[FİNAL] code_runs: Bir cevabın bir çalıştırılması (deneme veya resmi değerlendirme).</summary>
public class CodeRun
{
    public long Id { get; set; }
    public long AnswerId { get; set; }
    public RunKind Kind { get; set; }
    public RunStatus Status { get; set; }

    /// <summary>Çalıştırılan kodun o anki kopyası; öğrenci sonra kodu değiştirse de bu değişmez.</summary>
    public required string CodeSnapshot { get; set; }

    /// <summary>Kodun SHA-256 özeti (64 onaltılık karakter); aynı kod tekrar ölçülmez.</summary>
    public required string CodeHash { get; set; }

    /// <summary>Yasaklı çağrı taramasında reddedildi (ör. system()).</summary>
    public bool ScanRejected { get; set; }

    public bool? CompiledOk { get; set; }
    public string? CompilerOutput { get; set; }
    public DateTimeOffset RequestedAt { get; set; }
    public DateTimeOffset? StartedAt { get; set; }
    public DateTimeOffset? FinishedAt { get; set; }

    public Answer? Answer { get; set; }
    public List<CompileDiagnostic> Diagnostics { get; set; } = [];
    public List<TestResult> TestResults { get; set; } = [];
    public List<ComplexityMeasurement> Measurements { get; set; } = [];
    public ComplexityResult? ComplexityResult { get; set; }
}
