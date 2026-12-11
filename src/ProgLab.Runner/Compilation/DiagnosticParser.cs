using System.Text.RegularExpressions;
using ProgLab.Shared.Enums;

namespace ProgLab.Runner.Compilation;

/// <summary>Derleyici mesajı; compile_diagnostics satırına karşılık gelir.</summary>
public sealed record CompilerDiagnostic(int? Line, int? Col, DiagnosticSeverity Severity, string Message);

/// <summary>gcc çıktısını "dosya:satır:sütun: error|warning: mesaj" biçiminden ayrıştırır.</summary>
public static partial class DiagnosticParser
{
    public static IReadOnlyList<CompilerDiagnostic> Parse(string compilerOutput)
    {
        var result = new List<CompilerDiagnostic>();
        foreach (var raw in compilerOutput.Split('\n'))
        {
            var line = raw.TrimEnd('\r');
            var located = LocatedRegex().Match(line);
            if (located.Success)
            {
                result.Add(new(
                    int.Parse(located.Groups["line"].Value),
                    located.Groups["col"].Success ? int.Parse(located.Groups["col"].Value) : null,
                    located.Groups["sev"].Value == "warning" ? DiagnosticSeverity.Warning : DiagnosticSeverity.Error,
                    located.Groups["msg"].Value.Trim()));
                continue;
            }

            // Bağlayıcı hataları satır numarası taşımaz: "undefined reference to `foo'" gibi.
            var linker = LinkerRegex().Match(line);
            if (linker.Success)
            {
                result.Add(new(null, null, DiagnosticSeverity.Error, linker.Groups["msg"].Value.Trim()));
            }
        }

        return result;
    }

    [GeneratedRegex(@"^(?<file>.+?):(?<line>\d+):(?:(?<col>\d+):)?\s*(?<sev>fatal error|error|warning):\s*(?<msg>.*)$", RegexOptions.CultureInvariant)]
    private static partial Regex LocatedRegex();

    [GeneratedRegex(@"(?<msg>undefined reference to .*|multiple definition of .*|cannot find -l\S+)$", RegexOptions.CultureInvariant)]
    private static partial Regex LinkerRegex();
}
