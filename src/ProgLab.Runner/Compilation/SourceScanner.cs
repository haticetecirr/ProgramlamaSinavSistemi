using System.Text;
using System.Text.RegularExpressions;

namespace ProgLab.Runner.Compilation;

/// <summary>Taramada bulunan yasaklı kullanım.</summary>
public sealed record ForbiddenUsage(int Line, string Token, string Reason);

/// <summary>
/// Derlemeden önce yasaklı çağrıları arar (Tasarım 15.3, adım 2). Yorumlar ve dizgeler önce ayıklanır,
/// böylece yorumdaki "system" kelimesi reddedilmez. Bu tarama tek başına güvenlik değildir;
/// asıl koruma <see cref="Execution.IProcessSandbox"/> sınırlarıdır.
/// </summary>
public static partial class SourceScanner
{
    private static readonly (Regex Pattern, string Reason)[] ForbiddenIdentifiers =
    [
        (Identifier("system|popen|_popen|_wpopen|_wsystem"), "Komut çalıştırma yasaktır."),
        (Identifier("fork|vfork|_?exec[lv]p?e?|_?wexec[lv]p?e?|_?spawn[lv]p?e?|_?wspawn[lv]p?e?|posix_spawnp?"), "Yeni süreç oluşturma yasaktır."),
        (Identifier("CreateProcess[AW]?|ShellExecute(?:Ex)?[AW]?|WinExec|CreateThread|_beginthread(?:ex)?|pthread_create"), "Süreç veya iş parçacığı oluşturma yasaktır."),
        (Identifier("socket|WSAStartup|connect|bind|listen|accept"), "Ağ erişimi yasaktır."),
        (Identifier("remove|rename|unlink|_unlink|rmdir|_rmdir|mkdir|_mkdir|CreateFile[AW]?|DeleteFile[AW]?|creat|_creat|_open|_wopen|_sopen|_wfopen|open|tmpfile"), "Dosya sistemini değiştirme yasaktır."),
        (Identifier("kill|raise|signal|exit_group|ptrace|setrlimit|asm|__asm__|_asm|__asm"), "Bu çağrı sınav ortamında yasaktır."),
    ];

    private static readonly string[] ForbiddenHeaders =
        ["windows.h", "winsock.h", "winsock2.h", "ws2tcpip.h", "process.h", "sys/socket.h", "netinet/in.h", "arpa/inet.h",
         "sys/wait.h", "spawn.h", "pthread.h", "sys/resource.h", "sys/ptrace.h"];

    public static IReadOnlyList<ForbiddenUsage> Scan(string source)
    {
        var findings = new List<ForbiddenUsage>();
        var withoutComments = Strip(source, stripStrings: false);
        // #include satırları ayrıca denetlenir; "sys/socket.h" içindeki "socket" çağrı sayılmasın.
        var code = IncludeLineRegex().Replace(Strip(source, stripStrings: true), m => new string(' ', m.Length));

        foreach (Match m in IncludeRegex().Matches(withoutComments))
        {
            var header = m.Groups["h"].Value.Trim().Replace('\\', '/').ToLowerInvariant();
            if (ForbiddenHeaders.Contains(header))
            {
                findings.Add(new(LineOf(withoutComments, m.Index), $"#include <{header}>", "Bu başlık dosyası yasaktır."));
            }
        }

        foreach (var (pattern, reason) in ForbiddenIdentifiers)
        {
            foreach (Match m in pattern.Matches(code))
            {
                findings.Add(new(LineOf(code, m.Index), m.Value, reason));
            }
        }

        // fopen/freopen yalnızca sabit "r"/"rb" kipiyle kullanılabilir. Kip değişkense doğrulanamaz, reddedilir.
        foreach (Match m in FopenRegex().Matches(withoutComments))
        {
            var mode = m.Groups["mode"];
            if (!mode.Success || mode.Value.IndexOfAny(['w', 'a', '+']) >= 0)
            {
                findings.Add(new(LineOf(withoutComments, m.Index), m.Groups["fn"].Value,
                    "Dosyaya yazma yasaktır; yalnızca \"r\" kipiyle okuma yapılabilir."));
            }
        }

        return findings.OrderBy(f => f.Line).ToList();
    }

    private static Regex Identifier(string alternatives) =>
        new($@"(?<![A-Za-z0-9_])(?:{alternatives})(?![A-Za-z0-9_])", RegexOptions.CultureInvariant);

    [GeneratedRegex(@"^[ \t]*#[ \t]*include[ \t]*[<""](?<h>[^>""\n]+)[>""]", RegexOptions.Multiline | RegexOptions.CultureInvariant)]
    private static partial Regex IncludeRegex();

    [GeneratedRegex(@"^[ 	]*#[ 	]*include[^
]*", RegexOptions.Multiline | RegexOptions.CultureInvariant)]
    private static partial Regex IncludeLineRegex();

    [GeneratedRegex(@"(?<![A-Za-z0-9_])(?<fn>fopen|freopen|fopen_s|freopen_s)\s*\((?:[^,()]|\([^()]*\))*,\s*(?:""(?<mode>[^""\n]*)"")?", RegexOptions.CultureInvariant)]
    private static partial Regex FopenRegex();

    private static int LineOf(string text, int index)
    {
        var line = 1;
        for (var i = 0; i < index; i++)
        {
            if (text[i] == '\n') line++;
        }

        return line;
    }

    /// <summary>Yorumları (ve istenirse dizge/karakter sabitlerini) boşlukla değiştirir; satır numaraları korunur.</summary>
    private static string Strip(string source, bool stripStrings)
    {
        var sb = new StringBuilder(source.Length);
        var i = 0;
        while (i < source.Length)
        {
            var c = source[i];
            var next = i + 1 < source.Length ? source[i + 1] : '\0';
            if (c == '/' && next == '/')
            {
                while (i < source.Length && source[i] != '\n') { sb.Append(' '); i++; }
            }
            else if (c == '/' && next == '*')
            {
                sb.Append("  "); i += 2;
                while (i < source.Length && !(source[i] == '*' && i + 1 < source.Length && source[i + 1] == '/'))
                {
                    sb.Append(source[i] == '\n' ? '\n' : ' '); i++;
                }
                if (i < source.Length) { sb.Append("  "); i += 2; }
            }
            else if (c is '"' or '\'')
            {
                var quote = c;
                sb.Append(c); i++;
                while (i < source.Length && source[i] != quote && source[i] != '\n')
                {
                    if (source[i] == '\\' && i + 1 < source.Length)
                    {
                        sb.Append(stripStrings ? "  " : source.Substring(i, 2)); i += 2;
                        continue;
                    }
                    sb.Append(stripStrings ? ' ' : source[i]); i++;
                }
                if (i < source.Length && source[i] == quote) { sb.Append(quote); i++; }
            }
            else
            {
                sb.Append(c); i++;
            }
        }

        return sb.ToString();
    }
}
