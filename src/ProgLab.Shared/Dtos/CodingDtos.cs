using ProgLab.Shared.Enums;

namespace ProgLab.Shared.Dtos;

/// <summary>[FİNAL] Kod sorusunun ayarları (coding_specs). Ağırlıklar boşsa sunucu varsayılanları kullanılır.</summary>
/// <param name="InputFormat">Karmaşıklık ölçümü girdi şablonu, JSON: {"template":"NIntegers","valueMin":-1000,"valueMax":1000}.</param>
public sealed record CodingSpecInput(
    string? StarterCode,
    string InputFormat,
    ComplexityClass ExpectedTimeComplexity,
    ComplexityClass ExpectedSpaceComplexity,
    int TimeLimitMs = 2000,
    int MemoryLimitKb = 262144,
    short? TestWeightPct = null,
    short? TimeComplexityWeightPct = null,
    short? SpaceComplexityWeightPct = null);

/// <summary>[FİNAL] Test case girişi. Ağırlık puanlamada kullanılır (Bölüm 22 K2: eğitmen verir, varsayılan 1).</summary>
public sealed record TestCaseInput(string InputData, string ExpectedOutput, bool IsHidden = false, decimal Weight = 1m);

public sealed record CodingSpecDto(
    string? StarterCode,
    string InputFormat,
    ComplexityClass ExpectedTimeComplexity,
    ComplexityClass ExpectedSpaceComplexity,
    int TimeLimitMs,
    int MemoryLimitKb,
    short? TestWeightPct,
    short? TimeComplexityWeightPct,
    short? SpaceComplexityWeightPct);

/// <summary>Eğitmene gösterilen test case; gizli testler dahil tamdır. Öğrenciye bu tip gönderilmez.</summary>
public sealed record TestCaseDto(int Id, short OrderNo, string InputData, string ExpectedOutput, bool IsHidden, decimal Weight);

/// <summary>Kaydedilmemiş taslak soruyu örnek çözümle doğrulama.</summary>
public sealed record ValidateCodingDraftRequest(CodingSpecInput Coding, IReadOnlyList<TestCaseInput> TestCases, string SolutionCode);

/// <summary>Kaydedilmiş soruyu örnek çözümle doğrulama.</summary>
public sealed record ValidateSolutionRequest(string SolutionCode);

public sealed record ScanFindingDto(int Line, string Token, string Reason);

public sealed record CompileDiagnosticDto(int? Line, int? Col, DiagnosticSeverity Severity, string Message);

public sealed record TestCaseCheckDto(
    short OrderNo,
    bool IsHidden,
    TestStatus Status,
    string InputData,
    string ExpectedOutput,
    string ActualOutput,
    decimal? ExecTimeMs,
    int? PeakMemoryKb);

/// <summary>
/// Örnek çözümle doğrulamanın sonucu. Passed: kod taramadan geçti, derlendi ve tüm testler OK.
/// Karmaşıklık uyumu F5'te (InputGenerator/ComplexityEstimator) eklenecek.
/// </summary>
public sealed record CodingValidationResult(
    bool Passed,
    IReadOnlyList<ScanFindingDto> ScanFindings,
    bool? CompiledOk,
    string? CompilerOutput,
    IReadOnlyList<CompileDiagnosticDto> Diagnostics,
    IReadOnlyList<TestCaseCheckDto> Tests,
    ComplexityCheckDto? Complexity = null);

/// <summary>
/// [F5] "Doğrula" sırasında örnek çözümün ölçülen karmaşıklığı ve beklenenle uyumu (Matches boşsa belirlenemedi).
/// Reason, tahminin gerekçesidir ("Program çok hızlı…" gibi); StopReason ölçümün neden durduğunu söyler.
/// </summary>
public sealed record ComplexityCheckDto(
    ComplexityStatus TimeStatus,
    ComplexityClass? TimeClass,
    decimal? TimeFitR2,
    bool? TimeMatches,
    string TimeReason,
    ComplexityStatus SpaceStatus,
    ComplexityClass? SpaceClass,
    decimal? SpaceFitR2,
    bool? SpaceMatches,
    string SpaceReason,
    string StopReason);
