using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ProgLab.Server.Services;
using ProgLab.Shared.Dtos;
using ProgLab.Shared.Enums;

namespace ProgLab.Server.Controllers;

/// <summary>[FİNAL] Tasarım 15.2: kod sorusu ayarları, test case'ler ve örnek çözümle doğrulama.</summary>
[ApiController]
[Route("api")]
[Authorize(Roles = nameof(UserRole.Instructor))]
public sealed class CodingQuestionsController(CodingQuestionService coding, CodingValidationService validation) : ControllerBase
{
    [HttpPut("questions/{id:int}/coding-spec")]
    public Task<CodingSpecDto> PutCodingSpec(int id, CodingSpecInput request, CancellationToken ct) =>
        coding.PutCodingSpecAsync(id, request, ct);

    [HttpGet("questions/{id:int}/test-cases")]
    public Task<IReadOnlyList<TestCaseDto>> ListTestCases(int id, CancellationToken ct) => coding.ListTestCasesAsync(id, ct);

    [HttpPost("questions/{id:int}/test-cases")]
    public async Task<ActionResult<TestCaseDto>> AddTestCase(int id, TestCaseInput request, CancellationToken ct) =>
        StatusCode(StatusCodes.Status201Created, await coding.AddTestCaseAsync(id, request, ct));

    [HttpPut("test-cases/{id:int}")]
    public Task<TestCaseDto> UpdateTestCase(int id, TestCaseInput request, CancellationToken ct) =>
        coding.UpdateTestCaseAsync(id, request, ct);

    [HttpDelete("test-cases/{id:int}")]
    public async Task<IActionResult> DeleteTestCase(int id, CancellationToken ct)
    {
        await coding.DeleteTestCaseAsync(id, ct);
        return Ok();
    }

    /// <summary>Kaydedilmiş soruyu örnek çözümle doğrular.</summary>
    [HttpPost("questions/{id:int}/validate")]
    public Task<CodingValidationResult> ValidateSaved(int id, ValidateSolutionRequest request, CancellationToken ct) =>
        coding.ValidateSavedAsync(id, request.SolutionCode, ct);

    /// <summary>Formdaki kaydedilmemiş hâli doğrular: eğitmen "Kaydet"ten önce hatayı görür.</summary>
    [HttpPost("questions/validate-coding")]
    public Task<CodingValidationResult> ValidateDraft(ValidateCodingDraftRequest request, CancellationToken ct) =>
        validation.ValidateDraftAsync(request, ct);
}
