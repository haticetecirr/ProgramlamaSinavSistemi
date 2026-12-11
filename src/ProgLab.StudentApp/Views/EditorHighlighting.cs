using System.Xml.Linq;
using AvaloniaEdit.Highlighting;
using AvaloniaEdit.Highlighting.Xshd;

namespace ProgLab.StudentApp.Views;

/// <summary>
/// [F9] Kod editörünün renkleri. AvaloniaEdit'in hazır C++ tanımı açık zemin için yazılmış: koyu temada anahtar
/// kelimeler (koyu mavi, siyah) okunmuyordu. Koyu temada aynı tanım okunur renklerle yeniden yüklenir.
/// </summary>
public static class EditorHighlighting
{
    private const string LanguageName = "C++";
    private const string ResourceName = "AvaloniaEdit.Highlighting.Resources.CPP-Mode.xshd";

    /// <summary>Koyu zemin için renkler (Visual Studio Code'un koyu temasına yakın; hepsi siyah zeminde okunur).</summary>
    internal static readonly IReadOnlyDictionary<string, string> DarkColors = new Dictionary<string, string>
    {
        ["Comment"] = "#6A9955",
        ["Character"] = "#CE9178",
        ["String"] = "#CE9178",
        ["Preprocessor"] = "#C586C0",
        ["Punctuation"] = "#D4D4D4",
        ["MethodName"] = "#DCDCAA",
        ["Digits"] = "#B5CEA8",
        ["CompoundKeywords"] = "#569CD6",
        ["This"] = "#569CD6",
        ["Operators"] = "#D4D4D4",
        ["Namespace"] = "#4EC9B0",
        ["Friend"] = "#CE9178",
        ["Modifiers"] = "#569CD6",
        ["TypeKeywords"] = "#4EC9B0",
        ["BooleanConstants"] = "#569CD6",
        ["Keywords"] = "#569CD6",
        ["LoopKeywords"] = "#C586C0",
        ["JumpKeywords"] = "#C586C0",
        ["ExceptionHandling"] = "#C586C0",
        ["ControlFlow"] = "#C586C0"
    };

    /// <summary>Koyu zeminde bilinmeyen bir renk adı kalırsa kullanılır (düz metin rengi).</summary>
    internal const string DarkFallback = "#D4D4D4";

    private static IHighlightingDefinition? _dark;

    public static IHighlightingDefinition? For(bool dark) =>
        dark ? _dark ??= LoadDark() : HighlightingManager.Instance.GetDefinition(LanguageName);

    private static IHighlightingDefinition LoadDark()
    {
        using var stream = typeof(HighlightingManager).Assembly.GetManifestResourceStream(ResourceName)
            ?? throw new InvalidOperationException($"Renk tanımı bulunamadı: {ResourceName}");
        var xml = XDocument.Load(stream);
        foreach (var color in xml.Descendants().Where(e => e.Name.LocalName == "Color"))
        {
            var name = (string?)color.Attribute("name") ?? "";
            color.SetAttributeValue("foreground", DarkColors.GetValueOrDefault(name, DarkFallback));
            color.SetAttributeValue("background", null);
        }

        using var reader = xml.CreateReader();
        return HighlightingLoader.Load(reader, HighlightingManager.Instance);
    }
}
