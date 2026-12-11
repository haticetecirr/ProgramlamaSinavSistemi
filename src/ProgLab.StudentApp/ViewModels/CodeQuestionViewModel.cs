using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ProgLab.Client.Core;
using ProgLab.Shared;
using ProgLab.Shared.Dtos;
using ProgLab.Shared.Enums;

namespace ProgLab.StudentApp.ViewModels;

/// <summary>[FİNAL] Editörde kırmızı (hata) veya sarı (uyarı) işaretlenecek satır.</summary>
public sealed record LineMarker(int Line, bool IsError, string Message);

/// <summary>[FİNAL] Bir açık testin son deneme sonucu.</summary>
public sealed record TestResultRow(string Title, bool IsOk, string? Input, string? Expected, string? Actual)
{
    public bool HasDetails => !IsOk;
}

/// <summary>
/// [FİNAL] Kod sorusu: editördeki kod otomatik kaydedilir (vize kayıt kuyruğu), "Çalıştır" açık testlerde dener.
/// Gizli testlerin yalnızca sayısı bilinir; karmaşıklık öğrenciden istenmez (Ç2).
/// </summary>
public sealed partial class CodeQuestionViewModel : PaperQuestionViewModel
{
    private readonly Action<PaperQuestionViewModel>? _onChanged;
    private readonly ICodeRunGateway? _runs;
    private readonly bool _hadSavedCode;
    private readonly long? _lastTrialRunId;
    private readonly int? _maxRuns;

    public CodeQuestionViewModel(StudentQuestionDto question, int number, StudentAnswerDto? saved, Action<PaperQuestionViewModel>? onChanged, ICodeRunGateway? runs)
        : base(question, number)
    {
        _onChanged = onChanged;
        _runs = runs;
        var coding = question.Coding ?? new StudentCodingDto(null, 2000, 262144, [], 0, null, 0, null);
        StarterCode = coding.StarterCode ?? "";
        _hadSavedCode = !string.IsNullOrWhiteSpace(saved?.CodeText);
        _codeText = _hadSavedCode ? saved!.CodeText! : StarterCode;
        _maxRuns = coding.MaxRuns;
        _runsUsed = coding.RunsUsed;
        _lastTrialRunId = coding.LastTrialRunId;
        OpenTests = coding.OpenTests;
        HiddenTestCount = coding.HiddenTestCount;
        LimitsText = $"Süre sınırı: test başına {coding.TimeLimitMs / 1000.0:0.##} sn · Bellek sınırı: {coding.MemoryLimitKb / 1024} MB";
    }

    public string StarterCode { get; }

    public IReadOnlyList<StudentOpenTestDto> OpenTests { get; }

    public bool HasOpenTests => OpenTests.Count > 0;

    public int HiddenTestCount { get; }

    public string HiddenTestsText => HiddenTestCount == 0
        ? "Gizli test yok."
        : $"Ayrıca {HiddenTestCount} gizli test var; bunlar teslimde değerlendirilir, içerikleri gösterilmez.";

    public string LimitsText { get; }

    [ObservableProperty]
    private string _codeText;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(RunsText), nameof(HasRunsLeft))]
    [NotifyCanExecuteChangedFor(nameof(RunCommand))]
    private int _runsUsed;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(RunCommand))]
    private bool _isRunning;

    /// <summary>Sınav kapandıysa ekran salt okunur olur; ExamPaperViewModel ayarlar.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(RunCommand))]
    private bool _isReadOnly;

    [ObservableProperty]
    private string? _runStatusText;

    [ObservableProperty]
    private string? _resultSummary;

    [ObservableProperty]
    private bool _resultIsOk;

    [ObservableProperty]
    private string? _errorMessage;

    /// <summary>[F5] Tahmini zaman ve bellek karmaşıklığı (ölçülmediyse nedeni); yoksa boş.</summary>
    [ObservableProperty]
    private string? _complexityText;

    public string ComplexityNote => CodeRunTexts.ComplexityNote;

    public ObservableCollection<string> Diagnostics { get; } = [];

    public ObservableCollection<TestResultRow> TestResults { get; } = [];

    /// <summary>Editörün işaretleyeceği satırlar; her sonuçta yeniden kurulur.</summary>
    [ObservableProperty]
    private IReadOnlyList<LineMarker> _markers = [];

    public bool HasRunsLeft => _maxRuns is not { } max || RunsUsed < max;

    public string RunsText => _maxRuns is { } max
        ? $"Deneme hakkı: {Math.Max(0, max - RunsUsed)} / {max} kaldı (derlenemeyen deneme haktan düşmez)"
        : "Deneme hakkı: sınırsız";

    public override bool IsAnswered => !string.IsNullOrWhiteSpace(CodeText) && (_hadSavedCode || CodeText != StarterCode);

    public override SaveAnswerRequest ToSaveRequest() => new(null, null, CodeText);

    partial void OnCodeTextChanged(string value) => NotifyAnswerChanged(_onChanged);

    /// <summary>Ekran yeniden açıldığında son denemenin sonucu tekrar gösterilir.</summary>
    public async Task LoadLastRunAsync()
    {
        if (_runs is null || _lastTrialRunId is not { } id)
        {
            return;
        }

        try
        {
            var run = await _runs.GetAsync(id);
            if (run.Status is RunStatus.Done or RunStatus.Failed)
            {
                Show(run);
            }
        }
        catch (ApiException)
        {
            // Son sonuç gösterilemese de soru çözülebilir.
        }
    }

    private bool CanRun() => _runs is not null && !IsRunning && !IsReadOnly && HasRunsLeft;

    [RelayCommand(CanExecute = nameof(CanRun))]
    private async Task RunAsync()
    {
        ErrorMessage = null;
        if (string.IsNullOrWhiteSpace(CodeText))
        {
            ErrorMessage = "Çalıştırmak için kod yazın.";
            return;
        }

        IsRunning = true;
        RunStatusText = "Gönderiliyor…";
        try
        {
            var request = await _runs!.RunAsync(ExamQuestionId, CodeText);
            RunStatusText = request.QueuePosition > 0
                ? $"Sırada: önünüzde {request.QueuePosition} çalıştırma var…"
                : "Derleniyor ve testler çalıştırılıyor…";
            var run = await _runs.WaitAsync(request.RunId);
            Show(run);
            if (run.ComplexityPending)
            {
                _ = ShowComplexityWhenReadyAsync(run.Id);
            }
        }
        catch (ApiException ex)
        {
            ErrorMessage = ex.Message;
            if (ex.Code == ErrorCodes.RunLimit && _maxRuns is { } max)
            {
                RunsUsed = max;
            }
        }
        finally
        {
            IsRunning = false;
            RunStatusText = null;
        }
    }

    /// <summary>Ekrandaki sonucun çalıştırması; eski bir ölçümün sonucu yeni denemenin üstüne yazılmasın.</summary>
    private long _shownRunId;

    /// <summary>
    /// [F8] Testler önce gösterilir; karmaşıklık ölçümü sırayla yapıldığından kalabalık sınıfta biraz sürebilir.
    /// Öğrenci bu arada kod yazmaya ve yeniden çalıştırmaya devam edebilir.
    /// </summary>
    private async Task ShowComplexityWhenReadyAsync(long runId)
    {
        if (_runs is null)
        {
            return;
        }

        try
        {
            using var timeout = new CancellationTokenSource(ComplexityWaitLimit);
            var run = await _runs.WaitForComplexityAsync(runId, timeout.Token);
            if (_shownRunId == runId)
            {
                ComplexityText = DescribeComplexity(run);
            }
        }
        catch (Exception e) when (e is ApiException or OperationCanceledException)
        {
            if (_shownRunId == runId)
            {
                ComplexityText = "Karmaşıklık sonucu alınamadı. Kodunuz testlerle değerlendirildi; tahmin yeniden çalıştırınca gelir.";
            }
        }
    }

    /// <summary>Karmaşıklık sonucunun en fazla bekleneceği süre (60 öğrencilik yük testinde son sonuç ~1 dk sürdü).</summary>
    public static TimeSpan ComplexityWaitLimit { get; set; } = TimeSpan.FromMinutes(5);

    private void Show(StudentCodeRunDto run)
    {
        _shownRunId = run.Id;
        RunsUsed = run.RunsUsed;
        Diagnostics.Clear();
        foreach (var d in run.Diagnostics)
        {
            Diagnostics.Add(CodeRunTexts.Diagnostic(d.Severity, d.Line, d.Column, d.Message));
        }

        Markers = run.Diagnostics
            .Where(d => d.Line is > 0)
            .Select(d => new LineMarker(d.Line!.Value, d.Severity == DiagnosticSeverity.Error, d.Message))
            .ToList();

        TestResults.Clear();
        foreach (var t in run.Tests)
        {
            var ok = t.Status == TestStatus.Ok;
            var time = t.ExecTimeMs is { } ms ? $" · {ms:0} ms" : "";
            TestResults.Add(new TestResultRow($"Test {t.OrderNo}: {CodeRunTexts.StatusLabel(t.Status)}{time}", ok, t.InputData, t.ExpectedOutput, (t.ActualOutput ?? "").Replace("\r\n", "\n")));
        }

        (ResultSummary, ResultIsOk) = Summarize(run);
        ComplexityText = DescribeComplexity(run);
    }

    private static string? DescribeComplexity(StudentCodeRunDto run)
    {
        if (run.Complexity is { } c)
        {
            return $"Tahmini karmaşıklık — zaman: {CodeRunTexts.ComplexityEstimate(c.TimeStatus, c.TimeClass)}, " +
                   $"bellek: {CodeRunTexts.ComplexityEstimate(c.SpaceStatus, c.SpaceClass)}";
        }

        if (run.ComplexityPending)
        {
            return "Karmaşıklık ölçülüyor… Testler tamamlandı; tahmin birkaç saniye içinde burada görünecek.";
        }

        // Karmaşıklık yalnızca en az bir test geçtiyse ölçülür (hatalı çıktı veren programınki anlamlı değildir).
        return run is { Status: RunStatus.Done, CompiledOk: true, Tests.Count: > 0 } && run.Tests.All(t => t.Status != TestStatus.Ok)
            ? "Karmaşıklık ölçülmedi: önce en az bir testin geçmesi gerekir."
            : null;
    }

    private (string Text, bool Ok) Summarize(StudentCodeRunDto run)
    {
        if (run.Status == RunStatus.Failed)
        {
            return ($"Çalıştırma tamamlanamadı. {run.CompilerOutput ?? "Tekrar deneyin; sürerse eğitmeninize bildirin."}", false);
        }

        if (run.ScanRejected)
        {
            return ("Kodunuzda izin verilmeyen bir kullanım var; derlenmedi. Bu deneme haktan düşmedi.", false);
        }

        if (run.CompiledOk == false)
        {
            return ("Derleme hatası. Hatalı satırlar editörde kırmızıyla işaretlendi. Bu deneme haktan düşmedi.", false);
        }

        if (run.Tests.Count == 0)
        {
            return ("Kod derlendi. Bu soruda açık test yok; testler teslimde çalıştırılır.", true);
        }

        var passed = run.Tests.Count(t => t.Status == TestStatus.Ok);
        return passed == run.Tests.Count
            ? ($"Açık testlerin tamamı geçti ({passed}/{run.Tests.Count}).", true)
            : ($"Açık testlerden {passed}/{run.Tests.Count} geçti.", false);
    }
}
