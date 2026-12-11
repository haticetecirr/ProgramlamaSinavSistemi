using Microsoft.EntityFrameworkCore;
using ProgLab.Client.Core;
using ProgLab.InstructorApp.ViewModels;
using ProgLab.Server.Tests.Infrastructure;
using ProgLab.Shared;
using ProgLab.Shared.Dtos;
using ProgLab.Shared.Enums;

namespace ProgLab.Server.Tests;

/// <summary>
/// [F6] FT-15 ve FT-16 uçtan uca: teslim → resmi değerlendirme (gerçek gcc) → ağırlıklı puan;
/// "Belirlenemedi" sonucunda geçici puan ve eğitmen kararıyla kesinleşme. gcc yoksa atlanır.
/// </summary>
public sealed class CodeGradingApiTests(MigratedDatabaseFixture fixture) : IClassFixture<MigratedDatabaseFixture>
{
    private const string Square = "#include <stdio.h>\nint main(void) {\n    long long n;\n    if (scanf(\"%lld\", &n) != 1) return 1;\n    printf(\"%lld\\n\", n * n);\n    return 0;\n}\n";

    // Yalnızca küçük girdilerde doğru: 3 ve 5 geçer, 7 (ağırlık 2) geçmez → t = 2/4. Karmaşıklık O(1).
    private const string SmallOnly = "#include <stdio.h>\nint main(void) {\n    long long n;\n    if (scanf(\"%lld\", &n) != 1) return 1;\n    printf(\"%lld\\n\", n < 6 ? n * n : 0);\n    return 0;\n}\n";

    private const string SingleN = """{ "template": "SingleN" }""";

    private async Task<int> PublishedExamAsync(string title, short? test = null, short? time = null, short? space = null)
    {
        var api = await TestAccounts.InstructorAsync(fixture.Server);
        var categoryId = (await api.GetCategoriesAsync())[0].Id;
        var question = await api.CreateQuestionAsync(new SaveQuestionRequest(
            categoryId, QuestionType.Coding, title, "Okunan sayının karesini yazdırın.", 10, null, null,
            new CodingSpecInput(null, SingleN, ComplexityClass.Constant, ComplexityClass.Constant,
                TestWeightPct: test, TimeComplexityWeightPct: time, SpaceComplexityWeightPct: space),
            [new TestCaseInput("3\n", "9\n"), new TestCaseInput("5\n", "25\n"), new TestCaseInput("7\n", "49\n", IsHidden: true, Weight: 2m)]));

        var classId = (await api.GetClassesAsync()).First(c => c.Name.Contains("A şubesi")).Id;
        var exam = await api.CreateExamAsync(new SaveExamRequest(title, null, ExamKind.Exam, classId, 40, null, null));
        await api.ReplaceExamQuestionsAsync(exam.Id, [new ExamQuestionInput(question.Id, 10, null)]);
        await api.PublishExamAsync(exam.Id);
        return exam.Id;
    }

    /// <summary>Öğrenci kodu kaydedip teslim eder; resmi değerlendirme bitince gönderim kimliği döner.</summary>
    private async Task<(long SubmissionId, ApiClient Student)> SubmitAsync(int examId, int studentIndex, string code)
    {
        var api = new ApiClient(fixture.Server.CreateClient(), new TokenStore());
        await api.FirstLoginAsync(TestAccounts.StudentNumber(studentIndex), TestAccounts.StudentEmail(studentIndex), TestAccounts.StudentPassword);
        var joined = await api.JoinExamAsync(examId);
        var paper = await api.GetPaperAsync(examId);
        await api.SaveAnswerAsync(joined.SubmissionId, paper.Questions.Single().ExamQuestionId, new SaveAnswerRequest(null, null, code));
        await api.SubmitAsync(joined.SubmissionId);

        var deadline = DateTime.UtcNow.AddSeconds(120);
        while (true)
        {
            await using var db = fixture.CreateDbContext();
            var pending = await db.CodeRuns.AnyAsync(r => r.Answer!.SubmissionId == joined.SubmissionId
                && (r.Status == RunStatus.Queued || r.Status == RunStatus.Running
                    || (r.Status == RunStatus.Done && r.CompiledOk == true && r.ComplexityResult == null && r.TestResults.Any(t => t.Status == TestStatus.Ok))));
            if (!pending && await db.Submissions.AnyAsync(s => s.Id == joined.SubmissionId && s.TotalScore != null))
            {
                return (joined.SubmissionId, api);
            }

            Assert.True(DateTime.UtcNow < deadline, "Resmi değerlendirme zamanında bitmedi.");
            await Task.Delay(200);
        }
    }

    [GccFact]
    public async Task FT15_ScoreFollowsWeights_70_15_15_And_50_25_25()
    {
        var defaultExam = await PublishedExamAsync("FT15 varsayılan");
        var customExam = await PublishedExamAsync("FT15 50/25/25", 50, 25, 25);

        var (defaultSubmission, _) = await SubmitAsync(defaultExam, 1, SmallOnly);
        var (customSubmission, _) = await SubmitAsync(customExam, 4, SmallOnly);

        var instructor = await TestAccounts.InstructorAsync(fixture.Server);
        var first = await instructor.GetSubmissionDetailAsync(defaultSubmission);
        var second = await instructor.GetSubmissionDetailAsync(customSubmission);

        // Önkoşul: O(1) ölçülmüş ve beklenenle uyumlu (ölçüm gürültüsü bu sınıfta F5'te güvenilir bulundu).
        foreach (var detail in new[] { first, second })
        {
            var c = Assert.IsType<CodingResultDto>(detail.Questions.Single().Coding);
            Assert.Equal(2m, c.PassedWeight);
            Assert.Equal(4m, c.TotalWeight);
            Assert.Equal(true, c.Complexity?.TimeMatches);
            Assert.Equal(true, c.Complexity?.SpaceMatches);
            Assert.False(detail.IsProvisional);
        }

        // 10 × (70 × 2/4 + 15 + 15) / 100 = 6,5   ·   10 × (50 × 2/4 + 25 + 25) / 100 = 7,5
        Assert.Equal(6.5m, first.TotalScore);
        Assert.Equal((short)70, first.Questions.Single().Coding!.TestWeightPct);
        Assert.Equal(7.5m, second.TotalScore);
        Assert.Equal((short)50, second.Questions.Single().Coding!.TestWeightPct);
    }

    [GccFact]
    public async Task FT16_Undetermined_IsProvisional_ThenInstructorDecisionMakesItFinal()
    {
        var examId = await PublishedExamAsync("FT16");
        var (submissionId, student) = await SubmitAsync(examId, 2, Square);
        var instructor = await TestAccounts.InstructorAsync(fixture.Server);

        var runId = (await instructor.GetSubmissionDetailAsync(submissionId)).Questions.Single().Coding!.OfficialRunId!.Value;

        // Ölçüm gürültüsüne bağlı kalmamak için "Belirlenemedi" sonucu veritabanında kurulur.
        await using (var db = fixture.CreateDbContext())
        {
            var result = await db.ComplexityResults.SingleAsync(c => c.CodeRunId == runId);
            result.TimeStatus = ComplexityStatus.Undetermined;
            result.TimeClass = null;
            result.TimeFitR2 = null;
            result.TimeMatches = null;
            await db.SaveChangesAsync();
        }

        // "Ölçüme göre" (karar yok) ile yeniden puanlanır: zaman payı bekliyor → geçici 8,5.
        var waiting = await instructor.DecideComplexityAsync(runId, new ComplexityDecisionRequest(null, null));
        Assert.Equal(new ComplexityDecisionResponse(8.5m, true, 8.5m), waiting);

        var row = (await instructor.GetExamResultsAsync(examId)).Rows.Single(r => r.SubmissionId == submissionId);
        Assert.True(row.IsProvisional);
        Assert.Equal("8.5 (geçici)", new ResultRow(row, 1).ScoreText.Replace(',', '.'));
        var detail = await instructor.GetSubmissionDetailAsync(submissionId);
        Assert.True(detail.IsProvisional);
        Assert.Equal("Zaman: Belirlenemedi, beklenen O(1) — karar bekliyor",
            QuestionResultRow.ComplexityLine("Zaman", ComplexityStatus.Undetermined, null, ComplexityClass.Constant, null, null));

        // Eğitmen "uyumlu" der → puan kesinleşir.
        var decided = await instructor.DecideComplexityAsync(runId, new ComplexityDecisionRequest(true, null));
        Assert.Equal(new ComplexityDecisionResponse(10m, false, 10m), decided);

        row = (await instructor.GetExamResultsAsync(examId)).Rows.Single(r => r.SubmissionId == submissionId);
        Assert.False(row.IsProvisional);
        Assert.Equal(10m, row.TotalScore);
        var complexity = (await instructor.GetSubmissionDetailAsync(submissionId)).Questions.Single().Coding!.Complexity!;
        Assert.Equal(true, complexity.InstructorTimeDecision);

        await using (var db = fixture.CreateDbContext())
        {
            var result = await db.ComplexityResults.SingleAsync(c => c.CodeRunId == runId);
            Assert.NotNull(result.DecidedBy);
            var log = await db.ActivityLogs.Where(l => l.ExamId == examId && l.EventType == "COMPLEXITY_DECIDED").ToListAsync();
            Assert.Equal(2, log.Count);
        }

        // Öğrenci karar veremez.
        var forbidden = await Assert.ThrowsAsync<ApiException>(() => student.DecideComplexityAsync(runId, new ComplexityDecisionRequest(true, true)));
        Assert.Equal(403, forbidden.StatusCode);

        // Olmayan çalıştırma.
        var missing = await Assert.ThrowsAsync<ApiException>(() => instructor.DecideComplexityAsync(999_999, new ComplexityDecisionRequest(true, true)));
        Assert.Equal(ErrorCodes.CodeRunNotFound, missing.Code);
    }

    /// <summary>
    /// [F8] Yük testinde bulundu: teslim anında resmi değerlendirme henüz bitmediyse kod sorusunun puanı geçici olmalı.
    /// Önceden çalıştırma kaydı puanlamadan sonra yazıldığı için puan kesin 0 görünüyordu.
    /// </summary>
    [GccFact]
    public async Task Submit_ScoreIsProvisional_WhileOfficialRunIsPending()
    {
        var examId = await PublishedExamAsync("F8 bekleyen");
        var api = new ApiClient(fixture.Server.CreateClient(), new TokenStore());
        await api.FirstLoginAsync(TestAccounts.StudentNumber(5), TestAccounts.StudentEmail(5), TestAccounts.StudentPassword);
        var joined = await api.JoinExamAsync(examId);
        var paper = await api.GetPaperAsync(examId);
        await api.SaveAnswerAsync(joined.SubmissionId, paper.Questions.Single().ExamQuestionId, new SaveAnswerRequest(null, null, Square));

        await api.SubmitAsync(joined.SubmissionId);

        // Teslim yanıtı döndüğünde çalıştırma ya hâlâ bekliyordur (puan geçici) ya da bitmiştir (puan kesin).
        await using var db = fixture.CreateDbContext();
        var state = await db.Answers.Where(a => a.SubmissionId == joined.SubmissionId)
            .Select(a => new
            {
                a.IsProvisional,
                Run = db.CodeRuns.Where(r => r.AnswerId == a.Id && r.Kind == RunKind.Official).Select(r => (RunStatus?)r.Status).SingleOrDefault()
            })
            .SingleAsync();
        Assert.NotNull(state.Run);
        if (state.Run is RunStatus.Queued or RunStatus.Running)
        {
            Assert.True(state.IsProvisional);
        }

        // Değerlendirme bitince puan kesinleşir.
        var instructor = await TestAccounts.InstructorAsync(fixture.Server);
        var deadline = DateTime.UtcNow.AddSeconds(120);
        while (true)
        {
            var detail = await instructor.GetSubmissionDetailAsync(joined.SubmissionId);
            if (!detail.IsProvisional)
            {
                Assert.Equal(10m, detail.TotalScore);
                break;
            }

            Assert.True(DateTime.UtcNow < deadline, "Resmi değerlendirme zamanında bitmedi.");
            await Task.Delay(200);
        }
    }

    /// <summary>[F8] Testler geçti ama ölçüm sonucu yazılamadı (ör. ölçüm sırasında sunucu kapandı): eğitmen yine karar verir.</summary>
    [GccFact]
    public async Task Decision_CreatesResult_WhenMeasurementWasLost()
    {
        var examId = await PublishedExamAsync("F8 kayıp ölçüm");
        var (submissionId, _) = await SubmitAsync(examId, 6, Square);
        var instructor = await TestAccounts.InstructorAsync(fixture.Server);
        var runId = (await instructor.GetSubmissionDetailAsync(submissionId)).Questions.Single().Coding!.OfficialRunId!.Value;

        await using (var db = fixture.CreateDbContext())
        {
            await db.ComplexityMeasurements.Where(m => m.CodeRunId == runId).ExecuteDeleteAsync();
            await db.ComplexityResults.Where(c => c.CodeRunId == runId).ExecuteDeleteAsync();
        }

        var run = await instructor.GetCodeRunAsync(runId);
        Assert.True(run.ComplexityPending);

        var decided = await instructor.DecideComplexityAsync(runId, new ComplexityDecisionRequest(true, true));
        Assert.Equal(new ComplexityDecisionResponse(10m, false, 10m), decided);

        var complexity = (await instructor.GetCodeRunAsync(runId)).Complexity!;
        Assert.Equal(ComplexityStatus.Undetermined, complexity.TimeStatus);
        Assert.Equal(true, complexity.InstructorTimeDecision);
    }

    [GccFact]
    public async Task Decision_IsRejected_ForUnmeasuredRun()
    {
        var examId = await PublishedExamAsync("F6 ölçülmeyen");
        var (submissionId, _) = await SubmitAsync(examId, 3, "int main(void) { return 0; }\n");   // hiç test geçmez
        var instructor = await TestAccounts.InstructorAsync(fixture.Server);

        var detail = await instructor.GetSubmissionDetailAsync(submissionId);
        Assert.Equal(0m, detail.TotalScore);
        Assert.False(detail.IsProvisional);
        var coding = detail.Questions.Single().Coding!;
        Assert.Null(coding.Complexity);

        var error = await Assert.ThrowsAsync<ApiException>(() =>
            instructor.DecideComplexityAsync(coding.OfficialRunId!.Value, new ComplexityDecisionRequest(true, true)));
        Assert.Equal(ErrorCodes.ComplexityNotDecidable, error.Code);
        Assert.Equal(409, error.StatusCode);
    }
}
