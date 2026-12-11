using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ProgLab.Client.Core;
using ProgLab.Shared.Dtos;
using ProgLab.Shared.Enums;

namespace ProgLab.InstructorApp.ViewModels;

/// <summary>[F7] Çizgi grafiği serisi (n–süre, n–bellek). X ve Y aynı uzunluktadır.</summary>
public sealed record LineSeries(string Title, string XLabel, string YLabel, double[] X, double[] Y);

/// <summary>[F7] Çubuk grafiği: her çubuğun etiketi ve değeri.</summary>
/// <param name="Counts">[F9] Değerler sayım (öğrenci sayısı): eksende 0,2 gibi kesirli değerler gösterilmez.</param>
public sealed record BarSeries(string Title, string YLabel, string[] Labels, double[] Values, bool Counts = false);

/// <summary>[F7] Rapor metinleri; ekranlar ve testler aynı biçimi kullanır.</summary>
public static class ReportTexts
{
    public static string Percent(decimal? ratio) => ratio is { } r ? $"%{r * 100:0.#}" : "—";

    public static string Score(decimal? score) => score is { } s ? s.ToString("0.##") : "—";

    /// <param name="compact">[F9] Liste hücresi için kısa metin (R² yok): uzun metin dar sütunda yanındaki sütuna taşıyordu.</param>
    public static string Complexity(ComplexityStatus? status, ComplexityClass? value, decimal? r2, bool? ok, bool compact = false)
    {
        if (status is null) return "ölçülmedi";
        var measured = status == ComplexityStatus.Estimated && value is { } v ? v.ToBigO() : "Belirlenemedi";
        var fit = r2 is { } x && !compact ? $" (R² {x:0.00})" : "";
        var verdict = ok switch { true => " ✓", false => " ✗", null => " · karar bekliyor" };
        return $"{measured}{fit}{verdict}";
    }

    public static string Compile(CodingReportRowDto row) => row switch
    {
        { OfficialRunId: null } => "Kod yok",
        { RunStatus: RunStatus.Queued or RunStatus.Running } => "Değerlendiriliyor",
        { ScanRejected: true } => "Yasaklı çağrı",
        { CompiledOk: false } => $"Derlenemedi ({row.ErrorCount} hata)",
        { CompiledOk: true } => row.WarningCount > 0 ? $"Derlendi ({row.WarningCount} uyarı)" : "Derlendi",
        _ => "Tamamlanamadı"
    };

    /// <summary>Puan histogramı: 0–max aralığı eşit genişlikte <paramref name="bins"/> dilime bölünür; son dilim max'ı da içerir.</summary>
    public static BarSeries ScoreHistogram(IEnumerable<decimal> scores, decimal max, int bins = 5)
    {
        var counts = new double[bins];
        var width = max <= 0 ? 1 : max / bins;
        foreach (var score in scores)
        {
            var index = (int)Math.Min(bins - 1, Math.Max(0, Math.Floor(score / width)));
            counts[index]++;
        }

        var labels = Enumerable.Range(0, bins).Select(i => $"{i * width:0.#}–{(i + 1) * width:0.#}").ToArray();
        return new BarSeries("Puan dağılımı", "Öğrenci sayısı", labels, counts, Counts: true);
    }
}

/// <summary>[F7] Kod değerlendirme raporunda bir öğrenci–kod sorusu satırı.</summary>
public sealed class CodingReportRow(CodingReportRowDto row)
{
    public CodingReportRowDto Row { get; } = row;

    public string Student { get; } = $"{row.Username} · {row.FullName}";

    public string Question { get; } = $"Soru {row.OrderNo}";

    public string CompileText { get; } = ReportTexts.Compile(row);

    public string TestText { get; } = row.Tests.Count == 0 ? "—" : $"{row.PassedWeight:0.##}/{row.TotalWeight:0.##}";

    public string TimeText { get; } = ReportTexts.Complexity(row.TimeStatus, row.TimeClass, row.TimeFitR2, row.TimeOk, compact: true);

    public string SpaceText { get; } = ReportTexts.Complexity(row.SpaceStatus, row.SpaceClass, row.SpaceFitR2, row.SpaceOk, compact: true);

    /// <summary>[F9] Hücrenin ipucu: R² dahil tam metin.</summary>
    public string TimeDetail { get; } = ReportTexts.Complexity(row.TimeStatus, row.TimeClass, row.TimeFitR2, row.TimeOk);

    public string SpaceDetail { get; } = ReportTexts.Complexity(row.SpaceStatus, row.SpaceClass, row.SpaceFitR2, row.SpaceOk);

    public string ScoreText { get; } = ReportTexts.Score(row.Score) + (row.IsProvisional ? " (geçici)" : "");
}

/// <summary>[F7] Tasarım 17.2: derleme, test ve karmaşıklık sonuçları tek raporda; seçilen satırda n–süre ve n–bellek grafikleri.</summary>
public sealed partial class ComplexityReportViewModel(ApiClient api, int examId, Action onBack) : ObservableObject
{
    private List<CodingReportQuestionDto> _questions = [];

    public ObservableCollection<CodingReportRow> Rows { get; } = [];

    [ObservableProperty]
    private string _title = "";

    [ObservableProperty]
    private string _summaryText = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelection))]
    private CodingReportRow? _selectedRow;

    [ObservableProperty]
    private string _detailText = "";

    [ObservableProperty]
    private LineSeries? _timeChart;

    [ObservableProperty]
    private LineSeries? _memoryChart;

    [ObservableProperty]
    private string? _errorMessage;

    public bool HasSelection => SelectedRow is not null;

    public string Note => "Karmaşıklık ölçüme dayalı tahmindir. ✓ beklenenle uyumlu, ✗ beklenenden kötü (eğitmen kararı varsa o geçerlidir). " +
                          "Puan payları: test + zaman + bellek; geçici puanlar eğitmen kararından sonra kesinleşir.";

    [RelayCommand]
    private async Task LoadAsync()
    {
        try
        {
            var report = await api.GetComplexityReportAsync(examId);
            Title = $"{report.Title} — kod değerlendirme raporu";
            _questions = report.Questions.ToList();
            Rows.Clear();
            foreach (var row in report.Rows)
            {
                Rows.Add(new CodingReportRow(row));
            }

            var weights = string.Join(" · ", report.Questions.Select(q =>
                $"Soru {q.OrderNo}: beklenen zaman {q.ExpectedTime.ToBigO()}, bellek {q.ExpectedSpace.ToBigO()}; dağılım %{q.TestWeightPct}/%{q.TimeWeightPct}/%{q.SpaceWeightPct}"));
            SummaryText = report.Questions.Count == 0
                ? "Bu sınavda kod sorusu yok."
                : $"{report.Rows.Select(r => r.SubmissionId).Distinct().Count()} teslim · {weights}";
            ErrorMessage = null;
        }
        catch (ApiException ex)
        {
            ErrorMessage = ex.Message;
        }
    }

    partial void OnSelectedRowChanged(CodingReportRow? value) => _ = ShowDetailAsync(value);

    private async Task ShowDetailAsync(CodingReportRow? selected)
    {
        TimeChart = null;
        MemoryChart = null;
        if (selected is null)
        {
            DetailText = "";
            return;
        }

        DetailText = Describe(selected.Row, _questions.FirstOrDefault(q => q.ExamQuestionId == selected.Row.ExamQuestionId));
        if (selected.Row.OfficialRunId is not { } runId || selected.Row.TimeStatus is null)
        {
            return;
        }

        try
        {
            var run = await api.GetCodeRunAsync(runId);
            if (SelectedRow != selected || run.Complexity is not { } complexity) return;
            (TimeChart, MemoryChart) = Charts(complexity.Measurements);
        }
        catch (ApiException ex)
        {
            ErrorMessage = ex.Message;
        }
    }

    /// <summary>Her n için tekrarların en kısası (süre) ve medyanı (bellek): sunucudaki tahminle aynı özet.</summary>
    public static (LineSeries? Time, LineSeries? Memory) Charts(IReadOnlyList<ComplexityMeasurementDto> measurements)
    {
        var byN = measurements.Where(m => !m.TimedOut).GroupBy(m => m.N).OrderBy(g => g.Key).ToList();
        var time = byN.Where(g => g.Any(m => m.ExecTimeMs is not null))
            .Select(g => (N: (double)g.Key, Y: (double)g.Where(m => m.ExecTimeMs is not null).Min(m => m.ExecTimeMs!.Value)))
            .ToList();
        var memory = byN.Where(g => g.Any(m => m.PeakMemoryKb is not null))
            .Select(g => (N: (double)g.Key, Y: Median(g.Where(m => m.PeakMemoryKb is not null).Select(m => (double)m.PeakMemoryKb!.Value))))
            .ToList();

        return (
            time.Count == 0 ? null : new LineSeries("n – süre", "n", "süre (ms)", time.Select(p => p.N).ToArray(), time.Select(p => p.Y).ToArray()),
            memory.Count == 0 ? null : new LineSeries("n – bellek", "n", "ek bellek (KB)", memory.Select(p => p.N).ToArray(), memory.Select(p => p.Y).ToArray()));
    }

    private static double Median(IEnumerable<double> values)
    {
        var sorted = values.OrderBy(v => v).ToList();
        return sorted.Count % 2 == 1 ? sorted[sorted.Count / 2] : (sorted[sorted.Count / 2 - 1] + sorted[sorted.Count / 2]) / 2;
    }

    public static string Describe(CodingReportRowDto row, CodingReportQuestionDto? question)
    {
        var lines = new List<string> { $"{row.Username} · {row.FullName} · Soru {row.OrderNo}" };
        lines.Add($"Derleme: {ReportTexts.Compile(row)}" + (row.FirstError is { } error ? $" — ilk hata: {error}" : ""));
        if (row.Tests.Count > 0)
        {
            lines.Add($"Testler (ağırlıklı): {row.PassedWeight:0.##} / {row.TotalWeight:0.##}");
            lines.AddRange(row.Tests.Select(t =>
                $"  Test {t.OrderNo}{(t.IsHidden ? " (gizli)" : "")}: {CodeRunTexts.StatusLabel(t.Status)}" +
                (t.ExecTimeMs is { } ms ? $" · {ms:0.##} ms" : "") + (t.PeakMemoryKb is { } kb ? $" · {kb} KB" : "")));
        }

        var expectedTime = question is null ? "" : $" (beklenen {question.ExpectedTime.ToBigO()})";
        var expectedSpace = question is null ? "" : $" (beklenen {question.ExpectedSpace.ToBigO()})";
        lines.Add($"Zaman karmaşıklığı{expectedTime}: {ReportTexts.Complexity(row.TimeStatus, row.TimeClass, row.TimeFitR2, row.TimeOk)}");
        lines.Add($"Bellek karmaşıklığı{expectedSpace}: {ReportTexts.Complexity(row.SpaceStatus, row.SpaceClass, row.SpaceFitR2, row.SpaceOk)}");
        lines.Add($"Puan: test {row.TestPart:0.##} + zaman {row.TimePart:0.##} + bellek {row.SpacePart:0.##} = {ReportTexts.Score(row.Score)}" +
                  (row.IsProvisional ? " (geçici)" : " (kesin)"));
        lines.Add($"Deneme sayısı: {row.TrialCount}" +
                  (row.FirstCompiledAt is { } at ? $" · ilk başarılı derleme {at.ToLocalTime():dd.MM.yyyy HH:mm:ss}" : " · başarılı derleme yok"));
        return string.Join(Environment.NewLine, lines);
    }

    [RelayCommand]
    private void Back() => onBack();
}

/// <summary>[F7] Sınıf raporunda bir öğrenci satırı.</summary>
public sealed class ClassStudentRow(ClassStudentStatDto s)
{
    public string Username { get; } = s.Username;

    public string FullName { get; } = s.FullName;

    public string ScoreText { get; } = ReportTexts.Score(s.TotalScore) + (s.IsProvisional ? " (geçici)" : "");

    public string CorrectText { get; } = s.CorrectCount.ToString();

    public string TestText { get; } = ReportTexts.Percent(s.TestPassRatio);

    public string TimeText { get; } = s.AvgExecTimeMs is { } ms ? $"{ms:0.##} ms" : "—";

    public string MemoryText { get; } = s.PeakMemoryKb is { } kb ? $"{kb} KB" : "—";

    public string ComplexityText { get; } = $"{ReportTexts.Percent(s.TimeMatchRatio)} / {ReportTexts.Percent(s.SpaceMatchRatio)}";
}

/// <summary>[F7] Sınıf raporunda bir soru satırı.</summary>
public sealed class ClassQuestionRow(ClassQuestionStatDto q)
{
    public string Heading { get; } = $"Soru {q.OrderNo} · {q.Title}";

    public string TypeText { get; } = q.Type switch
    {
        QuestionType.MultipleChoice => "Çoktan seçmeli",
        QuestionType.Classic => "Klasik",
        _ => "Kod"
    };

    public string SuccessText { get; } = ReportTexts.Percent(q.SuccessRate);

    public string TimeText { get; } = q.AvgExecTimeMs is { } ms ? $"{ms:0.##} ms" : "—";

    public string MemoryText { get; } = q.PeakMemoryKb is { } kb ? $"{kb} KB" : "—";
}

/// <summary>[F7] Tasarım 17.3: sınıf bazında istatistikler ve grafikler.</summary>
public sealed partial class ClassReportViewModel(ApiClient api, int examId, Action onBack) : ObservableObject
{
    public ObservableCollection<ClassStudentRow> Students { get; } = [];

    public ObservableCollection<ClassQuestionRow> Questions { get; } = [];

    [ObservableProperty]
    private string _title = "";

    [ObservableProperty]
    private string _summaryText = "";

    [ObservableProperty]
    private string _complexityText = "";

    [ObservableProperty]
    private BarSeries? _scoreChart;

    [ObservableProperty]
    private BarSeries? _questionChart;

    [ObservableProperty]
    private BarSeries? _distributionChart;

    [ObservableProperty]
    private string? _errorMessage;

    public string Note => "Yalnızca teslim edilmiş gönderimler sayılır. Karmaşıklık uyumu: beklenenle uyumlu (veya eğitmenin uyumlu saydığı) " +
                         "ölçümlerin oranı; \"Belirlenemedi\" olup karar verilmemiş ölçümler orana girmez.";

    [RelayCommand]
    private async Task LoadAsync()
    {
        try
        {
            var report = await api.GetClassReportAsync(examId);
            Apply(report);
            ErrorMessage = null;
        }
        catch (ApiException ex)
        {
            ErrorMessage = ex.Message;
        }
    }

    public void Apply(ClassReportDto report)
    {
        Title = $"{report.Title} — sınıf raporu";
        SummaryText =
            $"{report.ClassName} · {report.ParticipantCount}/{report.MemberCount} öğrenci teslim etti · sınav toplamı {report.MaxPossibleScore:0.##}" +
            Environment.NewLine +
            $"Ortalama {ReportTexts.Score(report.AvgScore)} · medyan {ReportTexts.Score(report.MedianScore)} · " +
            $"en yüksek {ReportTexts.Score(report.MaxScore)} · en düşük {ReportTexts.Score(report.MinScore)} · " +
            $"ortalama geçen test oranı {ReportTexts.Percent(report.AvgTestPassRatio)}";
        ComplexityText =
            $"Zaman karmaşıklığı uyumu {ReportTexts.Percent(report.TimeMatchRate)} · bellek {ReportTexts.Percent(report.SpaceMatchRate)} · " +
            $"Belirlenemedi: zaman {report.TimeUndeterminedCount}, bellek {report.SpaceUndeterminedCount}";

        Students.Clear();
        foreach (var student in report.Students)
        {
            Students.Add(new ClassStudentRow(student));
        }

        Questions.Clear();
        foreach (var question in report.Questions)
        {
            Questions.Add(new ClassQuestionRow(question));
        }

        ScoreChart = report.Students.Count == 0
            ? null
            : ReportTexts.ScoreHistogram(report.Students.Select(s => s.TotalScore ?? 0m), report.MaxPossibleScore);
        QuestionChart = report.Questions.Count == 0
            ? null
            : new BarSeries("Soru bazında başarı", "Tam puan alanlar (%)",
                report.Questions.Select(q => $"S{q.OrderNo}").ToArray(),
                report.Questions.Select(q => (double)((q.SuccessRate ?? 0m) * 100)).ToArray());
        DistributionChart = report.Distribution.Count == 0
            ? null
            : new BarSeries("Ölçülen karmaşıklık dağılımı", "Öğrenci sayısı",
                report.Distribution.Select(d => $"S{d.OrderNo} {(d.IsTime ? "zaman" : "bellek")} {d.Class?.ToBigO() ?? "?"}").ToArray(),
                report.Distribution.Select(d => (double)d.Count).ToArray(), Counts: true);
    }

    [RelayCommand]
    private void Back() => onBack();
}
