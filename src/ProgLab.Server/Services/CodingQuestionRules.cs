using System.Text.Json;
using ProgLab.Server.Errors;
using ProgLab.Shared;
using ProgLab.Shared.Dtos;
using ProgLab.Shared.Enums;

namespace ProgLab.Server.Services;

/// <summary>[FİNAL] Kod sorusu ayarları ve test case kuralları; veritabanına gitmez, birim testle doğrulanır.</summary>
public static class CodingQuestionRules
{
    public const int MaxTestCases = 50;
    public const int MaxTestDataLength = 1024 * 1024;      // stdout sınırıyla aynı: 1 MB
    public const int MaxStarterCodeLength = 64 * 1024;
    public const int MaxSolutionLength = 64 * 1024;
    public const int MinTimeLimitMs = 100, MaxTimeLimitMs = 10_000;
    public const int MinMemoryLimitKb = 16 * 1024, MaxMemoryLimitKb = 1024 * 1024;
    public const decimal MaxWeight = 999.99m;              // numeric(5,2)

    /// <summary>Tasarım 16.3: karmaşıklık ölçümünde girdi üretme şablonları.</summary>
    public static readonly IReadOnlyList<string> InputTemplates = ["SingleN", "NIntegers", "NSortedIntegers", "NxNMatrix", "NString"];

    public static void Validate(CodingSpecInput? coding, IReadOnlyList<TestCaseInput>? testCases)
    {
        if (coding is null)
        {
            throw Unprocessable(ErrorCodes.CodingSpecRequired, "Kod sorusunda çalışma ayarları zorunludur.");
        }

        ValidateSpec(coding);
        ValidateTestCases(testCases);
    }

    public static void ValidateSpec(CodingSpecInput coding)
    {
        if (coding.StarterCode is { Length: > MaxStarterCodeLength })
            throw InvalidSpec("Başlangıç kodu en fazla 64 KB olabilir.");
        if (!Enum.IsDefined(coding.ExpectedTimeComplexity) || !Enum.IsDefined(coding.ExpectedSpaceComplexity))
            throw InvalidSpec("Beklenen zaman ve bellek karmaşıklığını seçin.");
        if (coding.TimeLimitMs is < MinTimeLimitMs or > MaxTimeLimitMs)
            throw InvalidSpec("Süre sınırı 100 ms ile 10 sn arasında olmalıdır.");
        if (coding.MemoryLimitKb is < MinMemoryLimitKb or > MaxMemoryLimitKb)
            throw InvalidSpec("Bellek sınırı 16 MB ile 1 GB arasında olmalıdır.");

        ValidateWeights(coding.TestWeightPct, coding.TimeComplexityWeightPct, coding.SpaceComplexityWeightPct);
        _ = NormalizeInputFormat(coding.InputFormat);
    }

    /// <summary>Ya üçü de boş (sunucu varsayılanı) ya da üçü de dolu ve toplamı 100. Veritabanındaki CHECK ile aynı kural.</summary>
    public static void ValidateWeights(short? test, short? time, short? space)
    {
        var values = new[] { test, time, space };
        if (values.All(v => v is null)) return;

        if (values.Any(v => v is null))
            throw InvalidSpec("Puan ağırlıklarının üçünü birden girin ya da üçünü de boş bırakın (varsayılan kullanılır).");
        if (values.Any(v => v is < 0 or > 100) || test + time + space != 100)
            throw InvalidSpec("Puan ağırlıklarının toplamı 100 olmalıdır.");
    }

    /// <summary>JSON'u doğrular ve tek biçime getirir: {"template":"…","valueMin":…,"valueMax":…}.</summary>
    public static string NormalizeInputFormat(string? inputFormat)
    {
        if (string.IsNullOrWhiteSpace(inputFormat))
            throw InvalidSpec("Karmaşıklık girdi şablonunu seçin.");

        JsonElement root;
        try
        {
            using var document = JsonDocument.Parse(inputFormat);
            root = document.RootElement.Clone();
        }
        catch (JsonException)
        {
            throw InvalidSpec("Girdi şablonu geçerli bir JSON değil.");
        }

        if (root.ValueKind != JsonValueKind.Object ||
            !root.TryGetProperty("template", out var template) || template.ValueKind != JsonValueKind.String ||
            !InputTemplates.Contains(template.GetString()))
        {
            throw InvalidSpec($"Girdi şablonu şunlardan biri olmalıdır: {string.Join(", ", InputTemplates)}.");
        }

        long? min = ReadInteger(root, "valueMin"), max = ReadInteger(root, "valueMax");
        if (min is not null && max is not null && min > max)
            throw InvalidSpec("Girdi şablonunda en küçük değer en büyük değerden büyük olamaz.");

        var normalized = new Dictionary<string, object> { ["template"] = template.GetString()! };
        if (min is not null) normalized["valueMin"] = min;
        if (max is not null) normalized["valueMax"] = max;
        return JsonSerializer.Serialize(normalized);
    }

    public static void ValidateTestCases(IReadOnlyList<TestCaseInput>? testCases)
    {
        if (testCases is null || testCases.Count == 0)
            throw Unprocessable(ErrorCodes.NoTestCases, "Kod sorusunda en az bir test case olmalıdır.");
        if (testCases.Count > MaxTestCases)
            throw InvalidTestCase($"Bir soruda en fazla {MaxTestCases} test case olabilir.");

        for (var i = 0; i < testCases.Count; i++)
        {
            ValidateTestCase(testCases[i], i + 1);
        }
    }

    public static void ValidateTestCase(TestCaseInput testCase, int number)
    {
        if (testCase.InputData is null || testCase.ExpectedOutput is null)
            throw InvalidTestCase($"Test {number}: girdi ve beklenen çıktı alanları gönderilmelidir.");
        if (string.IsNullOrWhiteSpace(testCase.ExpectedOutput))
            throw InvalidTestCase($"Test {number}: beklenen çıktı boş olamaz.");
        if (testCase.InputData.Length > MaxTestDataLength || testCase.ExpectedOutput.Length > MaxTestDataLength)
            throw InvalidTestCase($"Test {number}: girdi ve beklenen çıktı en fazla 1 MB olabilir.");
        if (testCase.Weight <= 0 || testCase.Weight > MaxWeight || decimal.Round(testCase.Weight, 2) != testCase.Weight)
            throw InvalidTestCase($"Test {number}: ağırlık 0'dan büyük, en fazla 999,99 ve en çok iki ondalıklı olmalıdır.");
    }

    public static void ValidateSolution(string? solutionCode)
    {
        if (string.IsNullOrWhiteSpace(solutionCode))
            throw new ApiException(StatusCodes.Status400BadRequest, ErrorCodes.InvalidRequest, "Örnek çözüm kodunu yazın.");
        if (solutionCode.Length > MaxSolutionLength)
            throw new ApiException(StatusCodes.Status400BadRequest, ErrorCodes.InvalidRequest, "Örnek çözüm en fazla 64 KB olabilir.");
    }

    private static long? ReadInteger(JsonElement root, string name)
    {
        if (!root.TryGetProperty(name, out var value) || value.ValueKind == JsonValueKind.Null) return null;
        if (value.ValueKind != JsonValueKind.Number || !value.TryGetInt64(out var number) || Math.Abs(number) > 1_000_000_000)
            throw InvalidSpec($"Girdi şablonunda '{name}' -1.000.000.000 ile 1.000.000.000 arasında bir tamsayı olmalıdır.");
        return number;
    }

    private static ApiException InvalidSpec(string title) => Unprocessable(ErrorCodes.InvalidCodingSpec, title);

    private static ApiException InvalidTestCase(string title) => Unprocessable(ErrorCodes.InvalidTestCase, title);

    private static ApiException Unprocessable(string code, string title) => new(StatusCodes.Status422UnprocessableEntity, code, title);
}
