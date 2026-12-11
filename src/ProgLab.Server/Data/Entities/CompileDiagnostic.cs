using ProgLab.Shared.Enums;

namespace ProgLab.Server.Data.Entities;

/// <summary>[FİNAL] compile_diagnostics: Derleyicinin bildirdiği hata veya uyarı.</summary>
public class CompileDiagnostic
{
    public long Id { get; set; }
    public long CodeRunId { get; set; }

    /// <summary>Editörde işaretlenecek konum; derleyici vermezse boştur.</summary>
    public int? Line { get; set; }
    public int? Col { get; set; }

    public DiagnosticSeverity Severity { get; set; }
    public required string Message { get; set; }

    public CodeRun? CodeRun { get; set; }
}
