using ProgLab.Shared.Enums;

namespace ProgLab.Shared.Dtos;

/// <summary>[F7] Raporda bir test case'in sonucu (eğitmen raporu; gizli testler dahil).</summary>
public sealed record ReportTestDto(short OrderNo, bool IsHidden, decimal Weight, TestStatus Status, decimal? ExecTimeMs, int? PeakMemoryKb);

/// <summary>[F7] Kod değerlendirme raporundaki bir kod sorusu ve puan dağılımı.</summary>
public sealed record CodingReportQuestionDto(
    int ExamQuestionId,
    short OrderNo,
    string Title,
    decimal Points,
    ComplexityClass ExpectedTime,
    ComplexityClass ExpectedSpace,
    short TestWeightPct,
    short TimeWeightPct,
    short SpaceWeightPct);

/// <summary>
/// [F7] Tasarım 17.2: bir öğrenci–kod sorusu çifti tek satırda; derleme, test, karmaşıklık, puan payları ve deneme geçmişi.
/// Çalıştırma alanları teslimdeki son resmi değerlendirmeden gelir; değerlendirme yoksa boştur.
/// </summary>
public sealed record CodingReportRowDto(
    long SubmissionId,
    int StudentId,
    string Username,
    string FullName,
    int ExamQuestionId,
    short OrderNo,
    long? OfficialRunId,
    RunStatus? RunStatus,
    bool? CompiledOk,
    bool ScanRejected,
    int ErrorCount,
    int WarningCount,
    string? FirstError,
    decimal PassedWeight,
    decimal TotalWeight,
    IReadOnlyList<ReportTestDto> Tests,
    ComplexityStatus? TimeStatus,
    ComplexityClass? TimeClass,
    decimal? TimeFitR2,
    bool? TimeOk,
    ComplexityStatus? SpaceStatus,
    ComplexityClass? SpaceClass,
    decimal? SpaceFitR2,
    bool? SpaceOk,
    decimal TestPart,
    decimal TimePart,
    decimal SpacePart,
    decimal? Score,
    bool IsProvisional,
    int TrialCount,
    DateTimeOffset? FirstCompiledAt);

public sealed record ComplexityReportDto(
    int ExamId,
    string Title,
    IReadOnlyList<CodingReportQuestionDto> Questions,
    IReadOnlyList<CodingReportRowDto> Rows);

/// <summary>[F7] Soru bazında başarı; kod sorularında resmi değerlendirmelerin ortalama süresi ve tepe belleği.</summary>
public sealed record ClassQuestionStatDto(
    int ExamQuestionId,
    short OrderNo,
    QuestionType Type,
    string Title,
    decimal Points,
    decimal? SuccessRate,
    decimal? AvgExecTimeMs,
    int? PeakMemoryKb);

/// <summary>[F7] Öğrenci bazında özet (v_submission_summary); yalnızca teslim edenler.</summary>
public sealed record ClassStudentStatDto(
    int StudentId,
    string Username,
    string FullName,
    long SubmissionId,
    SubmissionStatus Status,
    decimal? TotalScore,
    int CorrectCount,
    decimal? TestPassRatio,
    decimal? AvgExecTimeMs,
    int? PeakMemoryKb,
    decimal? TimeMatchRatio,
    decimal? SpaceMatchRatio,
    bool IsProvisional);

/// <summary>[F7] Kod sorusunda ölçülen karmaşıklık sınıfı dağılımı; Class boşsa "Belirlenemedi".</summary>
public sealed record ComplexityDistributionDto(int ExamQuestionId, short OrderNo, bool IsTime, ComplexityClass? Class, int Count);

/// <summary>[F7] Tasarım 17.3: sınıf bazında istatistikler (v_exam_class_stats ve v_submission_summary).</summary>
public sealed record ClassReportDto(
    int ExamId,
    string Title,
    string ClassName,
    decimal MaxPossibleScore,
    int MemberCount,
    int ParticipantCount,
    decimal? AvgScore,
    decimal? MedianScore,
    decimal? MaxScore,
    decimal? MinScore,
    decimal? AvgTestPassRatio,
    decimal? TimeMatchRate,
    decimal? SpaceMatchRate,
    int TimeUndeterminedCount,
    int SpaceUndeterminedCount,
    IReadOnlyList<ClassQuestionStatDto> Questions,
    IReadOnlyList<ClassStudentStatDto> Students,
    IReadOnlyList<ComplexityDistributionDto> Distribution);
