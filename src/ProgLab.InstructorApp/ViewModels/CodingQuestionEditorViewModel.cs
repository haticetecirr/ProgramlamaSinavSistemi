using System.Collections.ObjectModel;
using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ProgLab.Client.Core;
using ProgLab.Shared.Dtos;
using ProgLab.Shared.Enums;

namespace ProgLab.InstructorApp.ViewModels;

public sealed record ComplexityOption(ComplexityClass Value, string Label)
{
    public static readonly IReadOnlyList<ComplexityOption> All =
    [
        new(ComplexityClass.Constant, "O(1)"),
        new(ComplexityClass.Logarithmic, "O(log n)"),
        new(ComplexityClass.Linear, "O(n)"),
        new(ComplexityClass.Linearithmic, "O(n log n)"),
        new(ComplexityClass.Quadratic, "O(n²)"),
        new(ComplexityClass.Cubic, "O(n³)"),
        new(ComplexityClass.Exponential, "O(2ⁿ)")
    ];
}

/// <summary>Karmaşıklık ölçümünde girdi üretme şablonu (Tasarım 16.3).</summary>
public sealed record InputTemplateOption(string Value, string Label, bool UsesValueRange)
{
    public static readonly IReadOnlyList<InputTemplateOption> All =
    [
        new("SingleN", "Tek sayı: n (Fibonacci, asal sayma)", false),
        new("NIntegers", "n ve ardından n tamsayı (sıralama, en büyük)", true),
        new("NSortedIntegers", "n sıralı tamsayı + aranan değer (ikili arama)", true),
        new("NxNMatrix", "n ve n×n matris (matris çarpımı)", true),
        new("NString", "n uzunlukta harf dizisi (palindrom)", false)
    ];
}

/// <summary>Bir test case satırı; doğrulamadan sonra sonucunu da gösterir.</summary>
public sealed partial class TestCaseRow(Action<TestCaseRow> remove) : ObservableObject
{
    [ObservableProperty]
    private int _number;

    [ObservableProperty]
    private string _inputData = "";

    [ObservableProperty]
    private string _expectedOutput = "";

    [ObservableProperty]
    private bool _isHidden;

    [ObservableProperty]
    private decimal? _weight = 1m;

    /// <summary>Örnek çözümle doğrulamanın bu testteki sonucu; doğrulanmadıysa boş.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasResult))]
    private string? _resultText;

    [ObservableProperty]
    private bool _resultIsOk;

    public bool HasResult => ResultText is not null;

    [RelayCommand]
    private void Remove() => remove(this);
}

/// <summary>
/// [FİNAL] Kod sorusu formu (CodingQuestionEditorView): başlangıç kodu, karmaşıklık beklentileri, sınırlar,
/// puan ağırlıkları, test case'ler ve örnek çözümle "Doğrula". Soru, QuestionEditorViewModel ile birlikte kaydedilir.
/// </summary>
public sealed partial class CodingQuestionEditorViewModel : ObservableObject
{
    public const int DefaultTimeLimitMs = 2000;
    public const int DefaultMemoryLimitMb = 256;

    private readonly ApiClient _api;

    public CodingQuestionEditorViewModel(ApiClient api)
    {
        _api = api;
        AddTestCaseRow();
    }

    public IReadOnlyList<ComplexityOption> ComplexityOptions => ComplexityOption.All;

    public IReadOnlyList<InputTemplateOption> InputTemplates => InputTemplateOption.All;

    public ObservableCollection<TestCaseRow> TestCases { get; } = [];

    public ObservableCollection<string> Diagnostics { get; } = [];

    public string ComplexityNote { get; } =
        "Karmaşıklık ölçüme dayalı tahmindir. Doğrula, örnek çözüm en az bir testi geçerse onu büyüyen girdilerle de çalıştırıp " +
        "ölçülen karmaşıklığı beklenenle karşılaştırır (birkaç saniye sürer). O(n) ile O(n log n) ölçümle en zor ayrılan sınıflardır.";

    /// <summary>[F5] Doğrulamada ölçülen zaman ve bellek karmaşıklığı, beklenenle karşılaştırmalı.</summary>
    public ObservableCollection<string> ComplexityResults { get; } = [];

    [ObservableProperty]
    private string _starterCode = "#include <stdio.h>\n\nint main(void) {\n    \n    return 0;\n}\n";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowValueRange))]
    private InputTemplateOption? _selectedTemplate = InputTemplateOption.All[1];

    [ObservableProperty]
    private decimal? _valueMin = -1_000_000;

    [ObservableProperty]
    private decimal? _valueMax = 1_000_000;

    [ObservableProperty]
    private ComplexityOption? _expectedTime = ComplexityOption.All[2];

    [ObservableProperty]
    private ComplexityOption? _expectedSpace = ComplexityOption.All[0];

    [ObservableProperty]
    private decimal? _timeLimitMs = DefaultTimeLimitMs;

    [ObservableProperty]
    private decimal? _memoryLimitMb = DefaultMemoryLimitMb;

    /// <summary>Açıkken ağırlıklar boş gönderilir ve sunucu varsayılanları kullanır.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(UseCustomWeights))]
    private bool _useDefaultWeights = true;

    [ObservableProperty]
    private decimal? _testWeight = 70;

    [ObservableProperty]
    private decimal? _timeWeight = 15;

    [ObservableProperty]
    private decimal? _spaceWeight = 15;

    [ObservableProperty]
    private string _solutionCode = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasValidationSummary))]
    private string? _validationSummary;

    [ObservableProperty]
    private bool _validationPassed;

    public bool ShowValueRange => SelectedTemplate?.UsesValueRange == true;

    public bool UseCustomWeights
    {
        get => !UseDefaultWeights;
        set => UseDefaultWeights = !value;
    }

    public bool HasValidationSummary => ValidationSummary is not null;

    public void Load(CodingSpecDto? spec, IReadOnlyList<TestCaseDto>? testCases)
    {
        if (spec is not null)
        {
            StarterCode = spec.StarterCode ?? "";
            ExpectedTime = ComplexityOption.All.FirstOrDefault(o => o.Value == spec.ExpectedTimeComplexity);
            ExpectedSpace = ComplexityOption.All.FirstOrDefault(o => o.Value == spec.ExpectedSpaceComplexity);
            TimeLimitMs = spec.TimeLimitMs;
            MemoryLimitMb = spec.MemoryLimitKb / 1024m;
            UseDefaultWeights = spec.TestWeightPct is null;
            if (spec.TestWeightPct is not null)
            {
                TestWeight = spec.TestWeightPct;
                TimeWeight = spec.TimeComplexityWeightPct;
                SpaceWeight = spec.SpaceComplexityWeightPct;
            }

            LoadInputFormat(spec.InputFormat);
        }

        TestCases.Clear();
        foreach (var t in testCases ?? [])
        {
            AddTestCaseRow(new TestCaseRow(RemoveTestCaseRow)
            {
                InputData = t.InputData,
                ExpectedOutput = t.ExpectedOutput,
                IsHidden = t.IsHidden,
                Weight = t.Weight
            });
        }

        if (TestCases.Count == 0)
        {
            AddTestCaseRow();
        }
    }

    /// <summary>Formu sunucuya gidecek ayar ve test case listesine çevirir; eksik alan varsa Türkçe hata döner.</summary>
    public string? TryBuild(out CodingSpecInput? spec, out IReadOnlyList<TestCaseInput> testCases)
    {
        spec = null;
        testCases = [];

        if (SelectedTemplate is null || ExpectedTime is null || ExpectedSpace is null)
            return "Girdi şablonunu ve beklenen zaman/bellek karmaşıklığını seçin.";
        if (TimeLimitMs is null || MemoryLimitMb is null)
            return "Süre ve bellek sınırını girin.";
        if (TestCases.Count == 0)
            return "En az bir test case ekleyin.";
        if (TestCases.Any(t => string.IsNullOrWhiteSpace(t.ExpectedOutput)))
            return "Her test case'in beklenen çıktısı dolu olmalıdır. Fazla satırı kaldırın.";
        if (TestCases.Any(t => t.Weight is null or <= 0))
            return "Test case ağırlıkları 0'dan büyük olmalıdır.";
        if (UseCustomWeights && (TestWeight ?? 0) + (TimeWeight ?? 0) + (SpaceWeight ?? 0) != 100)
            return "Puan ağırlıklarının toplamı 100 olmalıdır.";

        spec = new CodingSpecInput(
            string.IsNullOrWhiteSpace(StarterCode) ? null : StarterCode,
            BuildInputFormat(),
            ExpectedTime.Value,
            ExpectedSpace.Value,
            (int)TimeLimitMs.Value,
            (int)(MemoryLimitMb.Value * 1024),
            UseCustomWeights ? (short?)TestWeight : null,
            UseCustomWeights ? (short?)TimeWeight : null,
            UseCustomWeights ? (short?)SpaceWeight : null);
        testCases = TestCases.Select(t => new TestCaseInput(t.InputData, t.ExpectedOutput, t.IsHidden, t.Weight!.Value)).ToList();
        return null;
    }

    [RelayCommand]
    private void AddTestCase() => AddTestCaseRow();

    /// <summary>Formdaki (kaydedilmemiş) hâli örnek çözümle sınar; hiçbir şey kaydedilmez.</summary>
    [RelayCommand]
    private async Task ValidateAsync()
    {
        ClearResults();
        if (string.IsNullOrWhiteSpace(SolutionCode))
        {
            ShowSummary("Örnek çözüm kodunu yazın.", passed: false);
            return;
        }

        var error = TryBuild(out var spec, out var tests);
        if (error is not null)
        {
            ShowSummary(error, passed: false);
            return;
        }

        try
        {
            var result = await _api.ValidateCodingDraftAsync(new ValidateCodingDraftRequest(spec!, tests, SolutionCode));
            ShowResult(result);
        }
        catch (ApiException ex)
        {
            ShowSummary(ex.Message, passed: false);
        }
    }

    private void ShowResult(CodingValidationResult result)
    {
        foreach (var finding in result.ScanFindings)
        {
            Diagnostics.Add($"Satır {finding.Line}: {finding.Token} — {finding.Reason}");
        }

        foreach (var d in result.Diagnostics)
        {
            var where = d.Line is null ? "" : d.Col is null ? $"Satır {d.Line}: " : $"Satır {d.Line}, sütun {d.Col}: ";
            Diagnostics.Add($"{(d.Severity == DiagnosticSeverity.Error ? "Hata" : "Uyarı")} — {where}{d.Message}");
        }

        foreach (var check in result.Tests)
        {
            var row = TestCases.ElementAtOrDefault(check.OrderNo - 1);
            if (row is null) continue;
            row.ResultIsOk = check.Status == TestStatus.Ok;
            row.ResultText = check.Status == TestStatus.Ok
                ? $"OK · {check.ExecTimeMs:0.#} ms · {check.PeakMemoryKb} KB"
                : $"{StatusLabel(check.Status)} · Örnek çözümün çıktısı: {Shorten(check.ActualOutput)}";
        }

        if (result.Complexity is { } c)
        {
            ComplexityResults.Add(DescribeComplexity("Zaman", c.TimeStatus, c.TimeClass, c.TimeFitR2, c.TimeMatches, c.TimeReason, ExpectedTime));
            ComplexityResults.Add(DescribeComplexity("Bellek", c.SpaceStatus, c.SpaceClass, c.SpaceFitR2, c.SpaceMatches, c.SpaceReason, ExpectedSpace));
            ComplexityResults.Add($"Ölçüm: {c.StopReason}.");
        }
        else if (result.CompiledOk == true && result.Tests.All(t => t.Status != TestStatus.Ok))
        {
            ComplexityResults.Add("Karmaşıklık ölçülmedi: örnek çözüm hiçbir testi geçmedi.");
        }

        if (result.ScanFindings.Count > 0)
            ShowSummary("Örnek çözümde yasaklı bir çağrı var; derlenmedi.", passed: false);
        else if (result.CompiledOk == false)
            ShowSummary("Örnek çözüm derlenemedi. Hataları aşağıda görebilirsiniz.", passed: false);
        else if (result.Passed)
            ShowSummary($"Doğrulandı: {result.Tests.Count} test case'in tamamı örnek çözümle geçti.", passed: true);
        else
            ShowSummary($"{result.Tests.Count(t => t.Status != TestStatus.Ok)} test case örnek çözümle geçmedi. Beklenen çıktıyı veya çözümü kontrol edin.", passed: false);
    }

    public static string StatusLabel(TestStatus status) => CodeRunTexts.StatusLabel(status);

    private static string Shorten(string text)
    {
        var oneLine = text.Replace("\r", "").Replace("\n", "⏎").Trim('⏎');
        if (oneLine.Length == 0) return "(boş)";
        return oneLine.Length > 120 ? oneLine[..120] + "…" : oneLine;
    }

    /// <summary>"Zaman: O(n) ✓ beklenen O(n log n) ile uyumlu (R² 0,99)" veya "Zaman: Belirlenemedi — neden".</summary>
    public static string DescribeComplexity(string label, ComplexityStatus status, ComplexityClass? measured, decimal? r2,
        bool? matches, string reason, ComplexityOption? expected)
    {
        if (status != ComplexityStatus.Estimated || measured is null)
        {
            return $"{label}: Belirlenemedi — {reason}";
        }

        var fit = r2 is { } value ? $" (R² {value:0.00})" : "";
        var expectedText = expected is null ? "" : $" beklenen {expected.Label}";
        var verdict = matches switch
        {
            true => $"✓{expectedText} ile uyumlu",
            false => $"✗{expectedText} değerinden kötü",
            null => ""
        };
        // [F9] Ölçüm O(n) ile O(n log n)'yi ayıramaz (bkz. sunucudaki ComplexityAnalyzer.Matches); bu yüzden uyumlu sayıldı.
        var sameFamily = matches == true && measured == ComplexityClass.Linearithmic && expected?.Value == ComplexityClass.Linear
            ? " — O(n) ile O(n log n) ölçümle ayrılamadığından uyumlu sayıldı"
            : "";
        return $"{label}: {CodeRunTexts.ComplexityLabel(measured.Value)} {verdict}{fit}{sameFamily}".TrimEnd();
    }

    private void ShowSummary(string text, bool passed)
    {
        ValidationPassed = passed;
        ValidationSummary = text;
    }

    private void ClearResults()
    {
        ValidationSummary = null;
        Diagnostics.Clear();
        ComplexityResults.Clear();
        foreach (var row in TestCases)
        {
            row.ResultText = null;
        }
    }

    private string BuildInputFormat()
    {
        var format = new Dictionary<string, object> { ["template"] = SelectedTemplate!.Value };
        if (SelectedTemplate.UsesValueRange)
        {
            if (ValueMin is not null) format["valueMin"] = (long)ValueMin.Value;
            if (ValueMax is not null) format["valueMax"] = (long)ValueMax.Value;
        }

        return JsonSerializer.Serialize(format);
    }

    private void LoadInputFormat(string inputFormat)
    {
        try
        {
            using var document = JsonDocument.Parse(inputFormat);
            var root = document.RootElement;
            var template = root.TryGetProperty("template", out var t) ? t.GetString() : null;
            SelectedTemplate = InputTemplateOption.All.FirstOrDefault(o => o.Value == template) ?? SelectedTemplate;
            ValueMin = root.TryGetProperty("valueMin", out var min) && min.TryGetInt64(out var minValue) ? minValue : null;
            ValueMax = root.TryGetProperty("valueMax", out var max) && max.TryGetInt64(out var maxValue) ? maxValue : null;
        }
        catch (JsonException)
        {
            // Sunucu kayıtta biçimi doğruladığı için buraya düşülmez; düşülürse varsayılan şablon kalır.
        }
    }

    private void AddTestCaseRow(TestCaseRow? row = null)
    {
        TestCases.Add(row ?? new TestCaseRow(RemoveTestCaseRow));
        Renumber();
    }

    private void RemoveTestCaseRow(TestCaseRow row)
    {
        TestCases.Remove(row);
        Renumber();
    }

    private void Renumber()
    {
        for (var i = 0; i < TestCases.Count; i++)
        {
            TestCases[i].Number = i + 1;
        }
    }
}
