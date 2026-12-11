using Avalonia.Media;
using ProgLab.StudentApp.Views;

namespace ProgLab.Server.Tests;

/// <summary>[F9] Öğrenci kod editörünün renkleri koyu temada okunur olmalı (ekran kontrolünde anahtar kelimeler görünmüyordu).</summary>
public sealed class EditorHighlightingTests
{
    /// <summary>WCAG: normal metin için en az 4,5:1 kontrast.</summary>
    private const double MinContrast = 4.5;

    [Fact]
    public void DarkTheme_EveryColorIsReadableOnBlack()
    {
        var definition = EditorHighlighting.For(dark: true)!;
        var colors = definition.NamedHighlightingColors.ToList();
        Assert.NotEmpty(colors);
        Assert.Contains(colors, c => c.Name == "Keywords");

        Assert.All(colors, c =>
        {
            var color = c.Foreground!.GetColor(null!)!.Value;
            var contrast = (Luminance(color) + 0.05) / (Luminance(Colors.Black) + 0.05);
            Assert.True(contrast >= MinContrast, $"{c.Name}: {color} kontrast {contrast:0.0}");
        });
    }

    [Fact]
    public void LightTheme_KeepsBuiltInDefinition() =>
        Assert.Equal("C++", EditorHighlighting.For(dark: false)!.Name);

    private static double Luminance(Color c)
    {
        static double Channel(byte v)
        {
            var s = v / 255.0;
            return s <= 0.03928 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4);
        }

        return 0.2126 * Channel(c.R) + 0.7152 * Channel(c.G) + 0.0722 * Channel(c.B);
    }
}
