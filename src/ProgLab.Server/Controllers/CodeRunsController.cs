using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ProgLab.Server.CodeRuns;
using ProgLab.Server.Grading;
using ProgLab.Server.Security;
using ProgLab.Shared.Dtos;
using ProgLab.Shared.Enums;

namespace ProgLab.Server.Controllers;

/// <summary>[FİNAL] Tasarım 15.2: öğrencinin deneme çalıştırması ve sonuçlar.</summary>
[ApiController]
[Route("api")]
public sealed class CodeRunsController(CodeEvaluationService evaluation, GradingService grading) : ControllerBase
{
    /// <summary>Deneme: kod kaydedilir ve kuyruğa alınır; sonuç <c>CodeRunFinished</c> ile bildirilir.</summary>
    [HttpPost("student/submissions/{submissionId:long}/answers/{examQuestionId:int}/runs")]
    [Authorize(Roles = nameof(UserRole.Student))]
    public async Task<ActionResult<RunCodeResponse>> RequestTrial(long submissionId, int examQuestionId, RunCodeRequest request, CancellationToken ct) =>
        StatusCode(StatusCodes.Status202Accepted,
            await evaluation.RequestTrialAsync(submissionId, examQuestionId, request, User.GetUserId(), HttpContext.Connection.RemoteIpAddress, ct));

    /// <summary>Öğrencinin kendi çalıştırması (gizli test ayrıntısı olmadan).</summary>
    [HttpGet("student/code-runs/{id:long}")]
    [Authorize(Roles = nameof(UserRole.Student))]
    public Task<StudentCodeRunDto> GetForStudent(long id, CancellationToken ct) =>
        evaluation.GetForStudentAsync(id, User.GetUserId(), ct);

    /// <summary>Eğitmen için tam sonuç.</summary>
    [HttpGet("code-runs/{id:long}")]
    [Authorize(Roles = nameof(UserRole.Instructor))]
    public Task<CodeRunDto> GetForInstructor(long id, CancellationToken ct) =>
        evaluation.GetForInstructorAsync(id, ct);

    /// <summary>[F6] Eğitmenin karmaşıklık kararı; gönderim yeniden puanlanır.</summary>
    [HttpPut("code-runs/{id:long}/complexity-decision")]
    [Authorize(Roles = nameof(UserRole.Instructor))]
    public Task<ComplexityDecisionResponse> DecideComplexity(long id, ComplexityDecisionRequest request, CancellationToken ct) =>
        grading.DecideComplexityAsync(id, request, User.GetUserId(), HttpContext.Connection.RemoteIpAddress, ct);
}
