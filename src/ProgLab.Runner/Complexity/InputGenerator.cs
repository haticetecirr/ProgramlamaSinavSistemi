using System.Globalization;
using System.Text;
using System.Text.Json;

namespace ProgLab.Runner.Complexity;

/// <summary>[F5] Karmaşıklık ölçümü için girdi biçimi: şablon ve (varsa) değer aralığı. coding_specs.input_format'tan okunur.</summary>
public sealed record InputFormat(string Template, long ValueMin, long ValueMax)
{
    public const string SingleN = "SingleN";
    public const string NIntegers = "NIntegers";
    public const string NSortedIntegers = "NSortedIntegers";
    public const string NxNMatrix = "NxNMatrix";
    public const string NString = "NString";

    public static readonly IReadOnlyList<string> Templates = [SingleN, NIntegers, NSortedIntegers, NxNMatrix, NString];

    /// <summary>{"template":"NIntegers","valueMin":-1000000,"valueMax":1000000}. Aralık verilmemişse şablonun varsayılanı kullanılır.</summary>
    public static InputFormat Parse(string json)
    {
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        var template = root.GetProperty("template").GetString() ?? throw new FormatException("template boş.");
        if (!Templates.Contains(template))
        {
            throw new FormatException($"Bilinmeyen şablon: {template}");
        }

        var (defaultMin, defaultMax) = template == NxNMatrix ? (-100L, 100L) : (-1_000_000L, 1_000_000L);
        var min = root.TryGetProperty("valueMin", out var a) && a.ValueKind == JsonValueKind.Number ? a.GetInt64() : defaultMin;
        var max = root.TryGetProperty("valueMax", out var b) && b.ValueKind == JsonValueKind.Number ? b.GetInt64() : defaultMax;
        return new InputFormat(template, Math.Min(min, max), Math.Max(min, max));
    }
}

/// <summary>
/// [F5] Tasarım 16.3: şablona göre n büyüklüğünde girdi üretir. Aynı (şablon, n, tohum) her zaman aynı girdiyi verir;
/// böylece aynı sorudaki herkes aynı girdilerle ölçülür.
/// </summary>
public static class InputGenerator
{
    /// <summary>Girdi boyutu, üretmeden önce yaklaşık hesaplanır (n'i büyütmeden önce sınır kontrolü için).</summary>
    public static long EstimateBytes(InputFormat format, int n)
    {
        var perValue = Math.Max(Digits(format.ValueMin), Digits(format.ValueMax)) + 1;
        return format.Template switch
        {
            InputFormat.SingleN => 12,
            InputFormat.NIntegers => 12 + (long)n * perValue,
            InputFormat.NSortedIntegers => 24 + (long)n * perValue,
            InputFormat.NxNMatrix => 12 + (long)n * n * perValue,
            InputFormat.NString => 13 + (long)n,
            _ => long.MaxValue
        };
    }

    public static string Generate(InputFormat format, int n, int seed)
    {
        var random = new Random(seed);
        var text = new StringBuilder((int)Math.Min(EstimateBytes(format, n) + 16, int.MaxValue / 2));
        text.Append(n.ToString(CultureInfo.InvariantCulture)).Append('\n');

        switch (format.Template)
        {
            case InputFormat.SingleN:
                break;

            case InputFormat.NIntegers:
                AppendValues(text, n, () => Next(random, format));
                break;

            case InputFormat.NSortedIntegers:
                var values = new long[n];
                for (var i = 0; i < n; i++) values[i] = Next(random, format);
                Array.Sort(values);
                var index = 0;
                AppendValues(text, n, () => values[index++]);
                // Aranan değer: aralıktan rastgele (bulunabilir de bulunamayabilir de).
                text.Append(Next(random, format).ToString(CultureInfo.InvariantCulture)).Append('\n');
                break;

            case InputFormat.NxNMatrix:
                for (var row = 0; row < n; row++)
                {
                    AppendValues(text, n, () => Next(random, format));
                }

                break;

            case InputFormat.NString:
                for (var i = 0; i < n; i++) text.Append((char)('a' + random.Next(26)));
                text.Append('\n');
                break;

            default:
                throw new FormatException($"Bilinmeyen şablon: {format.Template}");
        }

        return text.ToString();
    }

    /// <summary>Tohum n'e bağlı ve sabittir; benchmark_inputs.seed olarak saklanır.</summary>
    public static int SeedFor(int n) => unchecked(20261210 + n * 7919);

    private static long Next(Random random, InputFormat format) => random.NextInt64(format.ValueMin, format.ValueMax + 1);

    private static void AppendValues(StringBuilder text, int count, Func<long> next)
    {
        for (var i = 0; i < count; i++)
        {
            if (i > 0) text.Append(' ');
            text.Append(next().ToString(CultureInfo.InvariantCulture));
        }

        text.Append('\n');
    }

    private static int Digits(long value) => value.ToString(CultureInfo.InvariantCulture).Length;
}
