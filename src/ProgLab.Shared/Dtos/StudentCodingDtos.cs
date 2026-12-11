using ProgLab.Shared.Enums;

namespace ProgLab.Shared.Dtos;

/// <summary>[FİNAL] Öğrenciye giden açık test. Gizli testler bu listede hiç yer almaz.</summary>
public sealed record StudentOpenTestDto(short OrderNo, string InputData, string ExpectedOutput);

/// <summary>
/// [FİNAL] Kod sorusunun öğrenciye giden kısmı. Beklenen karmaşıklık, ağırlıklar ve gizli testlerin içeriği yoktur;
/// gizli testlerin yalnızca sayısı gösterilir.
/// </summary>
/// <param name="MaxRuns">Soru başına deneme hakkı; boş = sınırsız. Yalnızca derlenen denemeler sayılır.</param>
/// <param name="LastTrialRunId">Son deneme; ekran yeniden açılınca sonucu tekrar gösterilir.</param>
public sealed record StudentCodingDto(
    string? StarterCode,
    int TimeLimitMs,
    int MemoryLimitKb,
    IReadOnlyList<StudentOpenTestDto> OpenTests,
    int HiddenTestCount,
    int? MaxRuns,
    int RunsUsed,
    long? LastTrialRunId);

/// <summary>[FİNAL] Deneme isteği: o anki kod. Sunucu kodu cevaba da kaydeder.</summary>
public sealed record RunCodeRequest(string CodeText);

/// <summary>[FİNAL] Deneme kuyruğa alındı. Sonuç <c>CodeRunFinished</c> bildirimiyle veya sorgulanarak alınır.</summary>
/// <param name="QueuePosition">İstek anında önünde bekleyen iş sayısı (0 = hemen başlar).</param>
public sealed record RunCodeResponse(long RunId, int QueuePosition);

/// <summary>[FİNAL] Bir çalıştırmada derleyici hatası/uyarısı veya yasaklı çağrı bulgusu.</summary>
public sealed record CodeDiagnosticDto(int? Line, int? Column, DiagnosticSeverity Severity, string Message);

/// <summary>[FİNAL] Öğrenciye gösterilen test sonucu (yalnızca açık testler).</summary>
public sealed record StudentTestResultDto(
    short OrderNo,
    TestStatus Status,
    string InputData,
    string ExpectedOutput,
    string? ActualOutput,
    decimal? ExecTimeMs);

/// <summary>[FİNAL] Öğrencinin gördüğü çalıştırma sonucu. Gizli testlerin girdisi, çıktısı ve sonucu yoktur.</summary>
/// <param name="CompiledOk">Henüz derlenmediyse veya tarama reddettiyse boş.</param>
public sealed record StudentCodeRunDto(
    long Id,
    RunKind Kind,
    RunStatus Status,
    bool ScanRejected,
    bool? CompiledOk,
    string? CompilerOutput,
    IReadOnlyList<CodeDiagnosticDto> Diagnostics,
    IReadOnlyList<StudentTestResultDto> Tests,
    int? MaxRuns,
    int RunsUsed,
    StudentComplexityDto? Complexity = null,
    bool ComplexityPending = false);

/// <summary>
/// [F5] Öğrencinin gördüğü karmaşıklık tahmini: yalnızca tahmin edilen sınıflar (sınıf boşsa "Belirlenemedi").
/// Beklenen karmaşıklık ve uyum bilgisi öğrenciye gönderilmez (ipucu olmasın).
/// </summary>
public sealed record StudentComplexityDto(
    ComplexityStatus TimeStatus,
    ComplexityClass? TimeClass,
    ComplexityStatus SpaceStatus,
    ComplexityClass? SpaceClass);

/// <summary>
/// [F6] Eğitmenin karmaşıklık kararı: true = uyumlu say, false = uyumsuz say, null = kararı kaldır (ölçüm geçerli olur).
/// </summary>
public sealed record ComplexityDecisionRequest(bool? Time, bool? Space);

/// <summary>[F6] Karardan sonra sorunun yeni puanı ve gönderimin toplamı.</summary>
public sealed record ComplexityDecisionResponse(decimal? AnswerScore, bool IsProvisional, decimal? TotalScore);

/// <summary>[F5] Ham ölçüm (eğitmen raporu ve grafikler için). Bellek, taban bellek çıkarılmış değerdir.</summary>
public sealed record ComplexityMeasurementDto(int N, short RepeatNo, decimal? ExecTimeMs, int? PeakMemoryKb, bool TimedOut);

/// <summary>[F5] Eğitmenin gördüğü karmaşıklık sonucu: tahmin, R², beklenenle uyum, eğitmen kararı ve ham ölçümler.</summary>
public sealed record ComplexityResultDto(
    ComplexityStatus TimeStatus,
    ComplexityClass? TimeClass,
    decimal? TimeFitR2,
    bool? TimeMatches,
    ComplexityStatus SpaceStatus,
    ComplexityClass? SpaceClass,
    decimal? SpaceFitR2,
    bool? SpaceMatches,
    ComplexityClass? ExpectedTime,
    ComplexityClass? ExpectedSpace,
    bool? InstructorTimeDecision,
    bool? InstructorSpaceDecision,
    IReadOnlyList<ComplexityMeasurementDto> Measurements);

/// <summary>[FİNAL] Eğitmenin gördüğü test sonucu (gizli testler dahil).</summary>
public sealed record TestResultDto(
    int TestCaseId,
    short OrderNo,
    bool IsHidden,
    decimal Weight,
    TestStatus Status,
    decimal? ExecTimeMs,
    int? PeakMemoryKb,
    string? ActualOutput);

/// <summary>[FİNAL] Eğitmen için tam çalıştırma sonucu.</summary>
public sealed record CodeRunDto(
    long Id,
    long AnswerId,
    RunKind Kind,
    RunStatus Status,
    string CodeSnapshot,
    bool ScanRejected,
    bool? CompiledOk,
    string? CompilerOutput,
    DateTimeOffset RequestedAt,
    DateTimeOffset? StartedAt,
    DateTimeOffset? FinishedAt,
    IReadOnlyList<CodeDiagnosticDto> Diagnostics,
    IReadOnlyList<TestResultDto> Tests,
    ComplexityResultDto? Complexity = null,
    bool ComplexityPending = false);

/// <summary>[FİNAL] Çalıştırma bitti bildirimi; yalnızca çalıştırmayı isteyen öğrenciye gider.</summary>
public sealed record CodeRunFinishedEvent(long RunId, int ExamQuestionId, RunStatus Status);
