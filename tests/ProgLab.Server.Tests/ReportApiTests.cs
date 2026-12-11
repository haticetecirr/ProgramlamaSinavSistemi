using Microsoft.EntityFrameworkCore;
using ProgLab.Client.Core;
using ProgLab.Server.Tests.Infrastructure;
using ProgLab.Shared.Dtos;
using ProgLab.Shared.Enums;

namespace ProgLab.Server.Tests;

/// <summary>
/// [F7] FT-17: sınıf raporu ve kod değerlendirme raporu. Rapordaki değerler, tablolardan bağımsız olarak
/// hesaplanan değerlerle karşılaştırılır. Gerçek gcc ile çalışır; gcc yoksa atlanır.
/// </summary>
public sealed class ReportApiTests(MigratedDatabaseFixture fixture) : IClassFixture<MigratedDatabaseFixture>
{
    private const string Square = "#include <stdio.h>\nint main(void) {\n    long long n;\n    if (scanf(\"%lld\", &n) != 1) return 1;\n    printf(\"%lld\\n\", n * n);\n    return 0;\n}\n";
    private const string SmallOnly = "#include <stdio.h>\nint main(void) {\n    long long n;\n    if (scanf(\"%lld\", &n) != 1) return 1;\n    printf(\"%lld\\n\", n < 6 ? n * n : 0);\n    return 0;\n}\n";
    private const string NoOutput = "int main(void) { return 0; }\n";
    private const string Broken = "int main(void) { return 0 }\n";

    /// <summary>PostgreSQL round() gibi: ortadaki değer sıfırdan uzağa yuvarlanır (C# varsayılanı çifte yuvarlar).</summary>
    private static decimal Db(decimal value, int digits) => decimal.Round(value, digits, MidpointRounding.AwayFromZero);

    private async Task<(int ExamId, int ClassId)> PublishedExamAsync(string title)
    {
        var api = await TestAccounts.InstructorAsync(fixture.Server);
        var categoryId = (await api.GetCategoriesAsync())[0].Id;
        var coding = await api.CreateQuestionAsync(new SaveQuestionRequest(
            categoryId, QuestionType.Coding, title, "Okunan sayının karesini yazdırın.", 10, null, null,
            new CodingSpecInput(null, """{ "template": "SingleN" }""", ComplexityClass.Constant, ComplexityClass.Constant),
            [new TestCaseInput("3\n", "9\n"), new TestCaseInput("5\n", "25\n"), new TestCaseInput("7\n", "49\n", IsHidden: true, Weight: 2m)]));

        var classId = (await api.GetClassesAsync()).First(c => c.Name.Contains("A şubesi")).Id;
        var exam = await api.CreateExamAsync(new SaveExamRequest(title, null, ExamKind.Exam, classId, 40, null, null));
        await api.ReplaceExamQuestionsAsync(exam.Id, [new ExamQuestionInput(coding.Id, 10, null)]);
        await api.PublishExamAsync(exam.Id);
        return (exam.Id, classId);
    }

    private async Task<long> SubmitAsync(int examId, int studentIndex, string code)
    {
        var api = new ApiClient(fixture.Server.CreateClient(), new TokenStore());
        await api.FirstLoginAsync(TestAccounts.StudentNumber(studentIndex), TestAccounts.StudentEmail(studentIndex), TestAccounts.StudentPassword);
        var joined = await api.JoinExamAsync(examId);
        var paper = await api.GetPaperAsync(examId);
        await api.SaveAnswerAsync(joined.SubmissionId, paper.Questions.Single().ExamQuestionId, new SaveAnswerRequest(null, null, code));
        await api.SubmitAsync(joined.SubmissionId);
        return joined.SubmissionId;
    }

    private async Task WaitForOfficialRunsAsync(int examId)
    {
        var deadline = DateTime.UtcNow.AddSeconds(120);
        while (true)
        {
            await using var db = fixture.CreateDbContext();
            var pending = await db.CodeRuns.AnyAsync(r => r.Answer!.Submission!.ExamId == examId
                && (r.Status == RunStatus.Queued || r.Status == RunStatus.Running))
                || await db.CodeRuns.AnyAsync(r => r.Answer!.Submission!.ExamId == examId && r.Status == RunStatus.Done && r.CompiledOk == true
                && r.ComplexityResult == null && r.TestResults.Any(t => t.Status == TestStatus.Ok));
            var unscored = await db.Submissions.AnyAsync(s => s.ExamId == examId && s.Status != SubmissionStatus.InProgress && s.TotalScore == null);
            if (!pending && !unscored) return;
            Assert.True(DateTime.UtcNow < deadline, "Resmi değerlendirme zamanında bitmedi.");
            await Task.Delay(200);
        }
    }

    [GccFact]
    public async Task FT17_ClassReport_MatchesValuesComputedFromTables()
    {
        var (examId, classId) = await PublishedExamAsync("FT17");
        await SubmitAsync(examId, 1, Square);
        await SubmitAsync(examId, 2, SmallOnly);
        await SubmitAsync(examId, 3, NoOutput);
        await SubmitAsync(examId, 4, Broken);
        await WaitForOfficialRunsAsync(examId);

        // Öğrenci 5 katılır ama teslim etmez: istatistiklere girmez.
        var waiting = new ApiClient(fixture.Server.CreateClient(), new TokenStore());
        await waiting.FirstLoginAsync(TestAccounts.StudentNumber(5), TestAccounts.StudentEmail(5), TestAccounts.StudentPassword);
        await waiting.JoinExamAsync(examId);

        var instructor = await TestAccounts.InstructorAsync(fixture.Server);
        var report = await instructor.GetClassReportAsync(examId);

        // Bağımsız hesap: doğrudan tablolardan.
        await using var db = fixture.CreateDbContext();
        var finished = await db.Submissions.Where(s => s.ExamId == examId && s.Status != SubmissionStatus.InProgress)
            .Select(s => new { s.Id, Score = s.TotalScore!.Value }).ToListAsync();
        var scores = finished.Select(f => f.Score).OrderBy(x => x).ToList();
        var median = scores.Count % 2 == 1 ? scores[scores.Count / 2] : (scores[scores.Count / 2 - 1] + scores[scores.Count / 2]) / 2;

        Assert.Equal(4, report.ParticipantCount);
        Assert.Equal(await db.ClassMembers.CountAsync(m => m.ClassId == classId), report.MemberCount);
        Assert.Equal(Db(scores.Average(), 2), report.AvgScore);
        Assert.Equal(median, report.MedianScore);
        Assert.Equal(scores.Max(), report.MaxScore);
        Assert.Equal(scores.Min(), report.MinScore);
        Assert.Equal(10m, report.MaxPossibleScore);

        var ids = finished.Select(f => f.Id).ToList();
        var answers = await db.Answers.Where(a => ids.Contains(a.SubmissionId)).Include(a => a.ExamQuestion).ToListAsync();
        var question = Assert.Single(report.Questions);
        Assert.Equal(Db((decimal)answers.Count(a => a.Score == a.ExamQuestion!.Points) / finished.Count, 4), question.SuccessRate);

        var runs = await db.CodeRuns.Where(r => ids.Contains(r.Answer!.SubmissionId) && r.Kind == RunKind.Official)
            .Include(r => r.TestResults).ThenInclude(t => t.TestCase).Include(r => r.ComplexityResult).ToListAsync();
        var complexities = runs.Select(r => r.ComplexityResult).OfType<ProgLab.Server.Data.Entities.ComplexityResult>().ToList();
        var timeOk = complexities.Select(c => c.InstructorTimeDecision ?? c.TimeMatches).Where(x => x is not null).ToList();
        var spaceOk = complexities.Select(c => c.InstructorSpaceDecision ?? c.SpaceMatches).Where(x => x is not null).ToList();
        Assert.Equal(Db((decimal)timeOk.Count(x => x == true) / timeOk.Count, 4), report.TimeMatchRate);
        Assert.Equal(Db((decimal)spaceOk.Count(x => x == true) / spaceOk.Count, 4), report.SpaceMatchRate);
        Assert.Equal(complexities.Count(c => c.TimeStatus == ComplexityStatus.Undetermined), report.TimeUndeterminedCount);

        // Geçen test oranı: derlenen kodlarda geçen ağırlık / toplam ağırlık; derlenmeyenin test sonucu yoktur.
        var ratios = runs.Where(r => r.TestResults.Count > 0)
            .Select(r => Db(r.TestResults.Where(t => t.Status == TestStatus.Ok).Sum(t => t.TestCase!.Weight) / r.TestResults.Sum(t => t.TestCase!.Weight), 4))
            .ToList();
        Assert.Equal(Db(ratios.Average(), 4), report.AvgTestPassRatio);

        Assert.Equal(4, report.Students.Count);
        var full = report.Students.Single(s => s.Username == TestAccounts.StudentNumber(1));
        Assert.Equal(10m, full.TotalScore);
        Assert.Equal(1, full.CorrectCount);
        Assert.Equal(1m, full.TestPassRatio);
        Assert.Equal(1m, full.TimeMatchRatio);
        Assert.False(full.IsProvisional);

        // Ölçülen karmaşıklık dağılımı: ölçülen (en az bir test geçen) iki çözüm.
        Assert.Equal(complexities.Count, report.Distribution.Where(d => d.IsTime).Sum(d => d.Count));
        Assert.NotNull(question.AvgExecTimeMs);
        Assert.NotNull(question.PeakMemoryKb);
    }

    [GccFact]
    public async Task ComplexityReport_ShowsCompileTestComplexityAndScoreParts()
    {
        var (examId, _) = await PublishedExamAsync("F7 kod raporu");
        await SubmitAsync(examId, 6, SmallOnly);
        await SubmitAsync(examId, 7, Broken);
        await WaitForOfficialRunsAsync(examId);

        var instructor = await TestAccounts.InstructorAsync(fixture.Server);
        var report = await instructor.GetComplexityReportAsync(examId);

        var q = Assert.Single(report.Questions);
        Assert.Equal(((short)70, (short)15, (short)15), (q.TestWeightPct, q.TimeWeightPct, q.SpaceWeightPct));
        Assert.Equal(2, report.Rows.Count);

        var partial = report.Rows.Single(r => r.Username == TestAccounts.StudentNumber(6));
        Assert.True(partial.CompiledOk);
        Assert.Equal((2m, 4m), (partial.PassedWeight, partial.TotalWeight));
        Assert.Equal(3, partial.Tests.Count);
        Assert.Contains(partial.Tests, t => t.IsHidden && t.Status == TestStatus.WrongAnswer);
        Assert.Equal(3.5m, partial.TestPart);
        Assert.Equal(partial.Score, partial.TestPart + partial.TimePart + partial.SpacePart);
        Assert.Equal(0, partial.TrialCount);
        Assert.NotNull(partial.FirstCompiledAt);

        var broken = report.Rows.Single(r => r.Username == TestAccounts.StudentNumber(7));
        Assert.False(broken.CompiledOk);
        Assert.True(broken.ErrorCount >= 1);
        Assert.False(string.IsNullOrWhiteSpace(broken.FirstError));
        Assert.Empty(broken.Tests);
        Assert.Equal(0m, broken.Score);
        Assert.Null(broken.TimeStatus);
    }

    [Fact]
    public async Task Reports_AreInstructorOnly_AndDraftExamIsNotFound()
    {
        var instructor = await TestAccounts.InstructorAsync(fixture.Server);
        var classId = (await instructor.GetClassesAsync()).First(c => c.Name.Contains("A şubesi")).Id;
        var draft = await instructor.CreateExamAsync(new SaveExamRequest("F7 taslak", null, ExamKind.Exam, classId, 40, null, null));

        var missing = await Assert.ThrowsAsync<ApiException>(() => instructor.GetClassReportAsync(draft.Id));
        Assert.Equal(404, missing.StatusCode);

        var student = new ApiClient(fixture.Server.CreateClient(), new TokenStore());
        await student.FirstLoginAsync(TestAccounts.StudentNumber(8), TestAccounts.StudentEmail(8), TestAccounts.StudentPassword);
        var forbidden = await Assert.ThrowsAsync<ApiException>(() => student.GetComplexityReportAsync(draft.Id));
        Assert.Equal(403, forbidden.StatusCode);
    }
}
