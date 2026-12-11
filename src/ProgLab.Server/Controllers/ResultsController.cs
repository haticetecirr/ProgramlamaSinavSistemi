using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ProgLab.Server.Services;
using ProgLab.Shared.Dtos;
using ProgLab.Shared.Enums;

namespace ProgLab.Server.Controllers;

[ApiController]
[Route("api")]
[Authorize(Roles = nameof(UserRole.Instructor))]
public sealed class ResultsController(ResultService results, ReportService reports) : ControllerBase
{
    [HttpGet("exams/{examId:int}/results")]
    public Task<ExamResultsDto> Results(int examId, CancellationToken ct) => results.GetResultsAsync(examId, ct);

    [HttpGet("submissions/{submissionId:long}")]
    public Task<SubmissionDetailDto> Submission(long submissionId, CancellationToken ct) => results.GetSubmissionAsync(submissionId, ct);

    /// <summary>[F7] Kod değerlendirme raporu: öğrenci–kod sorusu başına derleme, test, karmaşıklık ve puan.</summary>
    [HttpGet("exams/{examId:int}/reports/complexity")]
    public Task<ComplexityReportDto> ComplexityReport(int examId, CancellationToken ct) => reports.GetComplexityReportAsync(examId, ct);

    /// <summary>[F7] Sınıf bazında istatistikler.</summary>
    [HttpGet("exams/{examId:int}/reports/class-stats")]
    public Task<ClassReportDto> ClassReport(int examId, CancellationToken ct) => reports.GetClassReportAsync(examId, ct);
}
