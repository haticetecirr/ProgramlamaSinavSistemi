using Microsoft.EntityFrameworkCore;
using ProgLab.Server.Data;
using ProgLab.Server.Data.Entities;
using ProgLab.Server.Errors;
using ProgLab.Shared;
using ProgLab.Shared.Dtos;
using ProgLab.Shared.Enums;

namespace ProgLab.Server.Services;

/// <summary>
/// [FİNAL] Tasarım 15.2'deki ayrı uç noktalar: kod ayarı ve test case'lerin tek tek yönetimi.
/// Bunlar yalnızca kilitli olmayan soruda çalışır. Kilitli soru (yayınlanmış sınavda kullanılmış) değişmez;
/// eğitmen soruyu düzenleyip kaydeder (PUT /api/questions/{id}) ve vizedeki gibi yeni sürüm oluşur.
/// </summary>
public sealed class CodingQuestionService(AppDbContext db, CodingValidationService validation)
{
    public async Task<IReadOnlyList<TestCaseDto>> ListTestCasesAsync(int questionId, CancellationToken ct)
    {
        var question = await db.Questions.AsNoTracking().Include(q => q.TestCases)
            .SingleOrDefaultAsync(q => q.Id == questionId, ct) ?? throw QuestionNotFound();
        EnsureCoding(question);
        return question.TestCases.OrderBy(t => t.OrderNo).Select(QuestionService.ToDto).ToList();
    }

    public async Task<CodingSpecDto> PutCodingSpecAsync(int questionId, CodingSpecInput input, CancellationToken ct)
    {
        CodingQuestionRules.ValidateSpec(input);
        var question = await LoadEditableAsync(questionId, ct);

        var spec = question.CodingSpec ?? new CodingSpec { QuestionId = question.Id, InputFormat = "" };
        spec.StarterCode = string.IsNullOrWhiteSpace(input.StarterCode) ? null : input.StarterCode;
        spec.InputFormat = CodingQuestionRules.NormalizeInputFormat(input.InputFormat);
        spec.ExpectedTimeComplexity = input.ExpectedTimeComplexity;
        spec.ExpectedSpaceComplexity = input.ExpectedSpaceComplexity;
        spec.TimeLimitMs = input.TimeLimitMs;
        spec.MemoryLimitKb = input.MemoryLimitKb;
        spec.TestWeightPct = input.TestWeightPct;
        spec.TimeComplexityWeightPct = input.TimeComplexityWeightPct;
        spec.SpaceComplexityWeightPct = input.SpaceComplexityWeightPct;
        if (question.CodingSpec is null)
        {
            db.CodingSpecs.Add(spec);
        }

        question.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct);
        return QuestionService.ToDto(spec);
    }

    public async Task<TestCaseDto> AddTestCaseAsync(int questionId, TestCaseInput input, CancellationToken ct)
    {
        var question = await LoadEditableAsync(questionId, ct);
        if (question.TestCases.Count >= CodingQuestionRules.MaxTestCases)
        {
            throw new ApiException(StatusCodes.Status422UnprocessableEntity, ErrorCodes.InvalidTestCase,
                $"Bir soruda en fazla {CodingQuestionRules.MaxTestCases} test case olabilir.");
        }

        CodingQuestionRules.ValidateTestCase(input, question.TestCases.Count + 1);
        var testCase = new TestCase
        {
            QuestionId = question.Id,
            OrderNo = (short)(question.TestCases.Select(t => (int)t.OrderNo).DefaultIfEmpty(0).Max() + 1),
            InputData = input.InputData,
            ExpectedOutput = input.ExpectedOutput,
            IsHidden = input.IsHidden,
            Weight = input.Weight
        };
        db.TestCases.Add(testCase);
        question.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct);
        return QuestionService.ToDto(testCase);
    }

    public async Task<TestCaseDto> UpdateTestCaseAsync(int testCaseId, TestCaseInput input, CancellationToken ct)
    {
        var (question, testCase) = await LoadEditableTestCaseAsync(testCaseId, ct);
        CodingQuestionRules.ValidateTestCase(input, testCase.OrderNo);

        testCase.InputData = input.InputData;
        testCase.ExpectedOutput = input.ExpectedOutput;
        testCase.IsHidden = input.IsHidden;
        testCase.Weight = input.Weight;
        question.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct);
        return QuestionService.ToDto(testCase);
    }

    public async Task DeleteTestCaseAsync(int testCaseId, CancellationToken ct)
    {
        var (question, testCase) = await LoadEditableTestCaseAsync(testCaseId, ct);
        if (question.TestCases.Count <= 1)
        {
            throw new ApiException(StatusCodes.Status422UnprocessableEntity, ErrorCodes.NoTestCases, "Kod sorusunda en az bir test case kalmalıdır.");
        }

        db.TestCases.Remove(testCase);
        question.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct);
    }

    /// <summary>Kaydedilmiş soruyu (eski sürümler dahil) veritabanındaki ayar ve test case'lerle doğrular.</summary>
    public async Task<CodingValidationResult> ValidateSavedAsync(int questionId, string solutionCode, CancellationToken ct)
    {
        var question = await db.Questions.AsNoTracking()
            .Include(q => q.CodingSpec)
            .Include(q => q.TestCases)
            .SingleOrDefaultAsync(q => q.Id == questionId, ct) ?? throw QuestionNotFound();
        EnsureCoding(question);
        var spec = question.CodingSpec ?? throw new ApiException(StatusCodes.Status422UnprocessableEntity, ErrorCodes.CodingSpecRequired, "Kod sorusunun ayarları eksik.");

        var tests = question.TestCases.OrderBy(t => t.OrderNo)
            .Select(t => new ValidationTestCase(t.OrderNo, t.InputData, t.ExpectedOutput, t.IsHidden)).ToList();
        return await validation.ValidateAsync(solutionCode, tests, new ValidationSpec(spec.TimeLimitMs, spec.MemoryLimitKb, spec.InputFormat,
            spec.ExpectedTimeComplexity, spec.ExpectedSpaceComplexity), ct);
    }

    private async Task<Question> LoadEditableAsync(int questionId, CancellationToken ct)
    {
        var question = await db.Questions.Include(q => q.CodingSpec).Include(q => q.TestCases)
            .SingleOrDefaultAsync(q => q.Id == questionId && q.IsCurrent && !q.IsDeleted, ct) ?? throw QuestionNotFound();
        EnsureCoding(question);
        if (question.IsLocked)
        {
            throw new ApiException(StatusCodes.Status409Conflict, ErrorCodes.QuestionLocked,
                "Bu soru yayınlanmış bir sınavda kullanıldı. Soruyu düzenleyip kaydedin; yeni sürüm oluşur.");
        }

        return question;
    }

    private async Task<(Question Question, TestCase TestCase)> LoadEditableTestCaseAsync(int testCaseId, CancellationToken ct)
    {
        var questionId = await db.TestCases.Where(t => t.Id == testCaseId).Select(t => (int?)t.QuestionId).SingleOrDefaultAsync(ct)
            ?? throw new ApiException(StatusCodes.Status404NotFound, ErrorCodes.TestCaseNotFound, "Test case bulunamadı.");
        var question = await LoadEditableAsync(questionId, ct);
        return (question, question.TestCases.Single(t => t.Id == testCaseId));
    }

    private static void EnsureCoding(Question question)
    {
        if (question.Type != QuestionType.Coding)
        {
            throw new ApiException(StatusCodes.Status422UnprocessableEntity, ErrorCodes.NotCodingQuestion, "Bu işlem yalnızca kod soruları içindir.");
        }
    }

    private static ApiException QuestionNotFound() => new(StatusCodes.Status404NotFound, ErrorCodes.QuestionNotFound, "Soru bulunamadı.");
}
