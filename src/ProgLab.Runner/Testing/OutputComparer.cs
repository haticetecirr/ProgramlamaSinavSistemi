namespace ProgLab.Runner.Testing;

/// <summary>
/// Beklenen ve gerçek çıktıyı karşılaştırır (Tasarım 15.5): \r\n/\n farkı, satır sonu boşlukları ve
/// dosya sonundaki boş satırlar yok sayılır; diğer her karakter birebir karşılaştırılır.
/// </summary>
public static class OutputComparer
{
    public static bool Matches(string expected, string actual) =>
        Normalize(expected).SequenceEqual(Normalize(actual), StringComparer.Ordinal);

    private static List<string> Normalize(string text)
    {
        var lines = text.Replace("\r\n", "\n").Split('\n').Select(l => l.TrimEnd(' ', '\t', '\r')).ToList();
        while (lines.Count > 0 && lines[^1].Length == 0) lines.RemoveAt(lines.Count - 1);
        return lines;
    }
}
