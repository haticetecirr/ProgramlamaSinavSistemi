using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ProgLab.Client.Core;
using ProgLab.Shared.Dtos;
using ProgLab.Shared.Enums;

namespace ProgLab.InstructorApp.ViewModels;

/// <summary>[F6] Karmaşıklık kararı seçeneği: null = ölçüme göre (karar yok).</summary>
public sealed record DecisionOption(bool? Value, string Label)
{
    public static readonly IReadOnlyList<DecisionOption> All =
    [
        new(null, "Ölçüme göre"),
        new(true, "Uyumlu say"),
        new(false, "Uyumsuz say")
    ];

    public static DecisionOption For(bool? value) => All.First(o => o.Value == value);
}

/// <summary>Gönderimdeki bir soru; klasik soruda puan düzeltme, kod sorusunda karmaşıklık kararı alanları vardır.</summary>
public sealed partial class QuestionResultRow(QuestionResultDto question, Func<QuestionResultRow, Task> onSave,
    Func<QuestionResultRow, Task>? onDecide = null) : ObservableObject
{
    public QuestionResultDto Question { get; } = question;

    public string Heading { get; } = $"Soru {question.OrderNo} · {question.Points:0.##} puan";

    public string Text { get; } = question.Text;

    public string AnswerText { get; } = string.IsNullOrWhiteSpace(question.AnswerText) ? "(boş)" : question.AnswerText;

    public string CorrectAnswer { get; } = question.CorrectAnswer;

    public bool CanOverride { get; } = question.CanOverride;

    public string SaveName { get; } = $"Puanı kaydet: Soru {question.OrderNo}";

    public string ScoreName { get; } = $"Puan: Soru {question.OrderNo}";

    public string ScoreLabel { get; } = $"Puan (0–{question.Points:0.##})";

    public string NoteName { get; } = $"Not: Soru {question.OrderNo}";

    // [F6] Kod sorusu dökümü.
    public bool IsCoding { get; } = question.Coding is not null;

    public string CorrectAnswerLabel { get; } = question.Coding is not null ? "Değerlendirme ölçütleri:" : "Doğru cevap:";

    public string CodingBreakdown { get; } = question.Coding is { } c ? Breakdown(c) : "";

    public string TimeText { get; } = question.Coding?.Complexity is { } x
        ? ComplexityLine("Zaman", x.TimeStatus, x.TimeClass, x.ExpectedTime, x.TimeMatches, x.InstructorTimeDecision)
        : "";

    public string SpaceText { get; } = question.Coding?.Complexity is { } x
        ? ComplexityLine("Bellek", x.SpaceStatus, x.SpaceClass, x.ExpectedSpace, x.SpaceMatches, x.InstructorSpaceDecision)
        : "";

    public bool HasComplexity { get; } = question.Coding?.Complexity is not null;

    /// <summary>Karar yalnızca bitmiş ve ölçülmüş resmi değerlendirmede verilebilir.</summary>
    public bool CanDecide { get; } = question.Coding is { OfficialRunId: not null, Complexity: not null } && onDecide is not null;

    public IReadOnlyList<DecisionOption> DecisionOptions => DecisionOption.All;

    public string DecideName { get; } = $"Karmaşıklık kararını kaydet: Soru {question.OrderNo}";

    [ObservableProperty]
    private DecisionOption _timeDecision = DecisionOption.For(question.Coding?.Complexity?.InstructorTimeDecision);

    [ObservableProperty]
    private DecisionOption _spaceDecision = DecisionOption.For(question.Coding?.Complexity?.InstructorSpaceDecision);

    [RelayCommand]
    private Task DecideAsync() => onDecide?.Invoke(this) ?? Task.CompletedTask;

    private static string Breakdown(CodingResultDto c)
    {
        var run = c.OfficialRunId is null
            ? "Resmi değerlendirme yok (kod yazılmamış)."
            : c.RunStatus is RunStatus.Queued or RunStatus.Running ? "Resmi değerlendirme sürüyor."
            : c.ScanRejected ? "Kod yasaklı çağrı nedeniyle reddedildi."
            : c.CompiledOk == false ? "Kod derlenemedi."
            : c.RunStatus == RunStatus.Failed ? "Değerlendirme tamamlanamadı."
            : $"Geçen testler (ağırlıklı): {c.PassedWeight:0.##} / {c.TotalWeight:0.##}.";
        return $"{run} Puan dağılımı: test %{c.TestWeightPct}, zaman %{c.TimeWeightPct}, bellek %{c.SpaceWeightPct}.";
    }

    /// <summary>"Zaman: ölçülen O(n²), beklenen O(n) — uyumsuz · eğitmen kararı: uyumlu say".</summary>
    public static string ComplexityLine(string label, ComplexityStatus status, ComplexityClass? measured, ComplexityClass? expected,
        bool? matches, bool? decision)
    {
        var measuredText = status == ComplexityStatus.Estimated && measured is { } m ? $"ölçülen {m.ToBigO()}" : "Belirlenemedi";
        var expectedText = expected is { } e ? $", beklenen {e.ToBigO()}" : "";
        var verdict = matches switch { true => " — uyumlu", false => " — uyumsuz", null => decision is null ? " — karar bekliyor" : "" };
        var decided = decision switch { true => " · eğitmen kararı: uyumlu", false => " · eğitmen kararı: uyumsuz", null => "" };
        return $"{label}: {measuredText}{expectedText}{verdict}{decided}";
    }

    [ObservableProperty]
    private string _scoreText = FormatScore(question.Score, question.Points, question.GradedBy) + (question.IsProvisional ? " · geçici" : "");

    [ObservableProperty]
    private string? _noteText = question.GradedNote;

    [ObservableProperty]
    private string _scoreInput = question.Score?.ToString("0.##", CultureInfo.InvariantCulture) ?? "0";

    [ObservableProperty]
    private string? _noteInput = question.GradedNote;

    public void ShowOverride(decimal score, string? note)
    {
        ScoreText = FormatScore(score, Question.Points, GradedBy.Manual);
        NoteText = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
    }

    [RelayCommand]
    private Task SaveAsync() => onSave(this);

    private static string FormatScore(decimal? score, decimal points, GradedBy? by)
    {
        var source = by == GradedBy.Manual ? " · elle düzeltildi" : "";
        return score is { } value ? $"{value:0.##} / {points:0.##}{source}" : $"— / {points:0.##}";
    }
}

/// <summary>Tek öğrencinin soru bazında cevapları ve elle puan düzeltme.</summary>
public sealed partial class SubmissionDetailViewModel(ApiClient api, long submissionId, Action onBack) : ObservableObject
{
    private decimal _maxScore;
    private bool _isProvisional;

    public ObservableCollection<QuestionResultRow> Questions { get; } = [];

    [ObservableProperty]
    private string _title = "";

    [ObservableProperty]
    private string _studentText = "";

    [ObservableProperty]
    private string _totalText = "";

    [ObservableProperty]
    private string? _errorMessage;

    [ObservableProperty]
    private string? _statusMessage;

    public string GradingHint => "Klasik sorular kabul edilen cevaplarla birebir karşılaştırılır; farklı ifade edilmiş doğru cevaplar için puanı elle düzeltebilirsiniz. " +
                                 "Kod sorularında karmaşıklık \"Belirlenemedi\" ise puan geçicidir; uyumlu veya uyumsuz kararı verince kesinleşir. Karmaşıklık ölçüme dayalı tahmindir.";

    [RelayCommand]
    private async Task LoadAsync()
    {
        try
        {
            var detail = await api.GetSubmissionDetailAsync(submissionId);
            Title = detail.ExamTitle;
            _maxScore = detail.MaxScore;
            var state = detail.Status switch
            {
                SubmissionStatus.Submitted => "Teslim etti",
                SubmissionStatus.AutoSubmitted => "Otomatik teslim",
                _ => "Çözüyor"
            };
            var time = detail.SubmittedAt is { } at ? $" · {at.ToLocalTime():dd.MM.yyyy HH:mm:ss}" : "";
            StudentText = $"{detail.Username} · {detail.FullName} · {state}{time}";
            _isProvisional = detail.IsProvisional;
            ShowTotal(detail.TotalScore);

            Questions.Clear();
            foreach (var question in detail.Questions)
            {
                Questions.Add(new QuestionResultRow(question, SaveScoreAsync, DecideAsync));
            }

            ErrorMessage = null;
        }
        catch (ApiException ex)
        {
            ErrorMessage = ex.Message;
        }
    }

    [RelayCommand]
    private void Back() => onBack();

    private async Task SaveScoreAsync(QuestionResultRow row)
    {
        ErrorMessage = null;
        StatusMessage = null;

        // Türkçe klavyede virgül de yazılabilir.
        if (!decimal.TryParse(row.ScoreInput?.Trim().Replace(',', '.'), NumberStyles.Number, CultureInfo.InvariantCulture, out var score))
        {
            ErrorMessage = "Puan sayı olmalıdır.";
            return;
        }

        try
        {
            var result = await api.OverrideScoreAsync(row.Question.AnswerId!.Value, new OverrideScoreRequest(score, row.NoteInput));
            row.ShowOverride(result.Score, row.NoteInput);
            ShowTotal(result.TotalScore);
            StatusMessage = $"Soru {row.Question.OrderNo} puanı düzeltildi.";
        }
        catch (ApiException ex)
        {
            ErrorMessage = ex.Message;
        }
    }

    private void ShowTotal(decimal? total) =>
        TotalText = total is { } value
            ? $"Toplam: {value:0.##} / {_maxScore:0.##}{(_isProvisional ? " (geçici)" : "")}"
            : $"Toplam: — / {_maxScore:0.##}";

    /// <summary>[F6] Karmaşıklık kararı: kaydedilir, gönderim yeniden puanlanır ve ekran yenilenir.</summary>
    private async Task DecideAsync(QuestionResultRow row)
    {
        ErrorMessage = null;
        StatusMessage = null;
        try
        {
            await api.DecideComplexityAsync(row.Question.Coding!.OfficialRunId!.Value,
                new ComplexityDecisionRequest(row.TimeDecision.Value, row.SpaceDecision.Value));
            await LoadAsync();
            StatusMessage = $"Soru {row.Question.OrderNo} için karmaşıklık kararı kaydedildi; puan yeniden hesaplandı.";
        }
        catch (ApiException ex)
        {
            ErrorMessage = ex.Message;
        }
    }
}
