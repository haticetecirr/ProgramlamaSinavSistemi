using ProgLab.Shared.Enums;

namespace ProgLab.Shared.Dtos;

/// <summary>Sonuç listesi satırı. Status boşsa öğrenci sınava katılmamıştır; puan yalnızca teslim edenlerde vardır.</summary>
public sealed record ExamResultRowDto(
    int StudentId,
    string Username,
    string FullName,
    long? SubmissionId,
    SubmissionStatus? Status,
    DateTimeOffset? SubmittedAt,
    int? CorrectCount,
    decimal? TotalScore,
    bool IsProvisional = false);

public sealed record ExamResultsDto(
    int ExamId,
    string Title,
    ExamStatus Status,
    int TotalQuestions,
    decimal MaxScore,
    IReadOnlyList<ExamResultRowDto> Rows);

/// <summary>Gönderimdeki bir soru. Yalnızca eğitmene döner: doğru cevabı içerir.</summary>
public sealed record QuestionResultDto(
    int ExamQuestionId,
    short OrderNo,
    QuestionType Type,
    string Text,
    decimal Points,
    long? AnswerId,
    string? AnswerText,
    string CorrectAnswer,
    decimal? Score,
    GradedBy? GradedBy,
    string? GradedNote,
    bool CanOverride,
    bool IsProvisional = false,
    CodingResultDto? Coding = null);

/// <summary>
/// [F6] Kod sorusunun puan dökümü: son resmi değerlendirme, geçen testler, kullanılan ağırlıklar ve karmaşıklık
/// (ham ölçümler burada gelmez; <c>GET /api/code-runs/{id}</c> ile alınır).
/// </summary>
public sealed record CodingResultDto(
    long? OfficialRunId,
    RunStatus? RunStatus,
    bool? CompiledOk,
    bool ScanRejected,
    decimal PassedWeight,
    decimal TotalWeight,
    short TestWeightPct,
    short TimeWeightPct,
    short SpaceWeightPct,
    ComplexityResultDto? Complexity);

public sealed record SubmissionDetailDto(
    long SubmissionId,
    int ExamId,
    string ExamTitle,
    string Username,
    string FullName,
    SubmissionStatus Status,
    DateTimeOffset? SubmittedAt,
    decimal? TotalScore,
    decimal MaxScore,
    IReadOnlyList<QuestionResultDto> Questions,
    bool IsProvisional = false);

/// <summary>Log paneli satırı; saat UTC gelir, istemci yerel saatte gösterir.</summary>
public sealed record LogEntryDto(
    long Id,
    DateTimeOffset OccurredAt,
    string EventType,
    string Username,
    string FullName,
    string? Ip,
    string Text);
