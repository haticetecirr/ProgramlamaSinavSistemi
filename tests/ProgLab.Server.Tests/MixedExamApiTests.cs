using Microsoft.EntityFrameworkCore;
using ProgLab.Client.Core;
using ProgLab.Server.Tests.Infrastructure;
using ProgLab.Shared.Dtos;
using ProgLab.Shared.Enums;

namespace ProgLab.Server.Tests;

/// <summary>
/// [F10] Proje hedefi 1 ("tek arayüzde değerlendirme"): çoktan seçmeli, klasik ve C kod sorusu aynı sınavda.
/// Öğrenci üçünü tek kâğıtta görür ve cevaplar; teslimden sonra her soru kendi yöntemiyle puanlanır,
/// toplam puan ve sınıf raporu üç sorunun hepsini içerir. Gerçek gcc ile çalışır; gcc yoksa atlanır.
/// </summary>
public sealed class MixedExamApiTests(MigratedDatabaseFixture fixture) : IClassFixture<MigratedDatabaseFixture>
{
    private const string Square = "#include <stdio.h>\nint main(void) {\n    long long n;\n    if (scanf(\"%lld\", &n) != 1) return 1;\n    printf(\"%lld\\n\", n * n);\n    return 0;\n}\n";
    private const string Broken = "int main(void) { return 0 }\n";

    private async Task<int> PublishedMixedExamAsync()
    {
        var api = await TestAccounts.InstructorAsync(fixture.Server);
        var categoryId = (await api.GetCategoriesAsync())[0].Id;

        var mcq = await api.CreateQuestionAsync(new SaveQuestionRequest(
            categoryId, QuestionType.MultipleChoice, "Karma MCQ", "C'de dizilerin ilk indisi kaçtır?", 5, [new("0", true), new("1", false)], null));
        var classic = await api.CreateQuestionAsync(new SaveQuestionRequest(
            categoryId, QuestionType.Classic, "Karma klasik", "Son giren ilk çıkan veri yapısı?", 5, null, ["yığın", "stack"]));
        var coding = await api.CreateQuestionAsync(new SaveQuestionRequest(
            categoryId, QuestionType.Coding, "Karma kod", "Okunan sayının karesini yazdırın.", 10, null, null,
            new CodingSpecInput(null, """{ "template": "SingleN" }""", ComplexityClass.Constant, ComplexityClass.Constant),
            [new TestCaseInput("3\n", "9\n"), new TestCaseInput("7\n", "49\n", IsHidden: true)]));

        var classId = (await api.GetClassesAsync()).First(c => c.Name.Contains("A şubesi")).Id;
        var exam = await api.CreateExamAsync(new SaveExamRequest("Karma sınav", null, ExamKind.Exam, classId, 40, null, null));
        await api.ReplaceExamQuestionsAsync(exam.Id,
        [
            new ExamQuestionInput(mcq.Id, 1, 5m),
            new ExamQuestionInput(classic.Id, 2, 5m),
            new ExamQuestionInput(coding.Id, 3, 10m)
        ]);
        await api.PublishExamAsync(exam.Id);
        return exam.Id;
    }

    /// <summary>Öğrenci kâğıdı açar, üç soruyu cevaplar ve teslim eder.</summary>
    private async Task<long> AnswerAllAsync(int examId, int studentIndex, bool correct)
    {
        var api = new ApiClient(fixture.Server.CreateClient(), new TokenStore());
        await api.FirstLoginAsync(TestAccounts.StudentNumber(studentIndex), TestAccounts.StudentEmail(studentIndex), TestAccounts.StudentPassword);
        var joined = await api.JoinExamAsync(examId);
        var paper = await api.GetPaperAsync(examId);

        // Üç tür tek kâğıtta, sırasıyla.
        Assert.Equal([QuestionType.MultipleChoice, QuestionType.Classic, QuestionType.Coding], paper.Questions.Select(q => q.Type));
        var mcq = paper.Questions[0];
        var classic = paper.Questions[1];
        var coding = paper.Questions[2];
        Assert.Equal(2, mcq.Options.Count);
        Assert.NotNull(coding.Coding);

        var option = mcq.Options.Single(o => o.Text == (correct ? "0" : "1"));
        await api.SaveAnswerAsync(joined.SubmissionId, mcq.ExamQuestionId, new SaveAnswerRequest(option.Id, null));
        await api.SaveAnswerAsync(joined.SubmissionId, classic.ExamQuestionId, new SaveAnswerRequest(null, correct ? "Yığın" : "kuyruk"));
        await api.SaveAnswerAsync(joined.SubmissionId, coding.ExamQuestionId, new SaveAnswerRequest(null, null, correct ? Square : Broken));
        await api.SubmitAsync(joined.SubmissionId);
        return joined.SubmissionId;
    }

    private async Task WaitForScoresAsync(int examId)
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
            Assert.True(DateTime.UtcNow < deadline, "Değerlendirme zamanında bitmedi.");
            await Task.Delay(200);
        }
    }

    [GccFact]
    public async Task MixedExam_ScoresEachQuestionTypeAndReportsTotals()
    {
        var examId = await PublishedMixedExamAsync();
        var good = await AnswerAllAsync(examId, 1, correct: true);
        var bad = await AnswerAllAsync(examId, 2, correct: false);
        await WaitForScoresAsync(examId);

        var instructor = await TestAccounts.InstructorAsync(fixture.Server);

        // Doğru cevaplayan: MCQ 5 + klasik 5 + kod (testler %70 = 7, karmaşıklık payları ölçüme göre).
        var detail = await instructor.GetSubmissionDetailAsync(good);
        Assert.Equal(20m, detail.MaxScore);
        Assert.Equal(5m, detail.Questions[0].Score);
        Assert.Equal(5m, detail.Questions[1].Score);
        var code = detail.Questions[2];
        Assert.Equal(QuestionType.Coding, code.Type);
        Assert.True(code.Coding!.CompiledOk);
        Assert.Equal(code.Coding.TotalWeight, code.Coding.PassedWeight);
        Assert.InRange(code.Score!.Value, 7m, 10m);
        Assert.Equal(10m + code.Score.Value, detail.TotalScore);

        // Yanlış cevaplayan: üç sorudan da 0; derlenemeyen kodun test sonucu yok.
        var wrong = await instructor.GetSubmissionDetailAsync(bad);
        Assert.All(wrong.Questions, q => Assert.Equal(0m, q.Score));
        Assert.False(wrong.Questions[2].Coding!.CompiledOk);
        Assert.Equal(0m, wrong.TotalScore);

        // Sonuç listesi ve sınıf raporu üç soruyu birlikte sayar.
        var results = await instructor.GetExamResultsAsync(examId);
        Assert.Equal(3, results.TotalQuestions);
        Assert.Equal(20m, results.MaxScore);

        var report = await instructor.GetClassReportAsync(examId);
        Assert.Equal(2, report.ParticipantCount);
        Assert.Equal(3, report.Questions.Count);
        Assert.Equal(20m, report.MaxPossibleScore);
        var best = report.Students.Single(s => s.Username == TestAccounts.StudentNumber(1));
        Assert.True(best.CorrectCount >= 2, $"Doğru sayısı {best.CorrectCount}");
        Assert.Equal(1m, best.TestPassRatio);
        Assert.Equal(0, report.Students.Single(s => s.Username == TestAccounts.StudentNumber(2)).CorrectCount);
    }
}
