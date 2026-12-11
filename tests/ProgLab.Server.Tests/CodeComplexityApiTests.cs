using Microsoft.EntityFrameworkCore;
using ProgLab.Client.Core;
using ProgLab.InstructorApp.ViewModels;
using ProgLab.Server.Tests.Infrastructure;
using ProgLab.Shared.Dtos;
using ProgLab.Shared.Enums;
using ProgLab.StudentApp.ViewModels;

namespace ProgLab.Server.Tests;

/// <summary>
/// [F5] Karmaşıklık ölçümünün sunucuya bağlanması: denemede ölçüm, ölçüm girdilerinin saklanması, aynı kodun
/// sonucunun yeniden kullanılması, öğrenciye yalnızca tahminin gitmesi ve "Doğrula"da beklenenle karşılaştırma.
/// Gerçek gcc ile çalışır; gcc yoksa atlanır.
/// </summary>
public sealed class CodeComplexityApiTests(MigratedDatabaseFixture fixture) : IClassFixture<MigratedDatabaseFixture>
{
    private const string Square = "#include <stdio.h>\nint main(void) {\n    long long n;\n    if (scanf(\"%lld\", &n) != 1) return 1;\n    printf(\"%lld\\n\", n * n);\n    return 0;\n}\n";
    private const string SquarePlusOne = "#include <stdio.h>\nint main(void) {\n    long long n;\n    scanf(\"%lld\", &n);\n    printf(\"%lld\\n\", n * n + 1);\n    return 0;\n}\n";

    // Kareyi n kez toplayarak bulur: doğru ama O(n) (beklenen O(1) ile uyumsuz).
    private const string SquareByLoop = "#include <stdio.h>\nint main(void) {\n    long long n, i, s = 0;\n    if (scanf(\"%lld\", &n) != 1) return 1;\n    for (i = 0; i < 8 * n; i++) { volatile long long t = i; s += t % 3; }\n    printf(\"%lld\\n\", s >= 0 ? n * n : 0);\n    return 0;\n}\n";

    private const string SingleN = """{ "template": "SingleN" }""";

    private async Task<(int ExamId, int QuestionId)> PublishedExamAsync(string title)
    {
        var api = await TestAccounts.InstructorAsync(fixture.Server);
        var categoryId = (await api.GetCategoriesAsync())[0].Id;
        var question = await api.CreateQuestionAsync(new SaveQuestionRequest(
            categoryId, QuestionType.Coding, title, "Okunan sayının karesini yazdırın.", 10, null, null,
            new CodingSpecInput(null, SingleN, ComplexityClass.Constant, ComplexityClass.Constant),
            [new TestCaseInput("3\n", "9\n"), new TestCaseInput("5\n", "25\n")]));

        var classId = (await api.GetClassesAsync()).First(c => c.Name.Contains("A şubesi")).Id;
        var exam = await api.CreateExamAsync(new SaveExamRequest(title, null, ExamKind.Exam, classId, 40, null, null));
        await api.ReplaceExamQuestionsAsync(exam.Id, [new ExamQuestionInput(question.Id, 1, null)]);
        await api.PublishExamAsync(exam.Id);
        return (exam.Id, question.Id);
    }

    private async Task<(ApiClient Api, long SubmissionId, int ExamQuestionId, TokenStore Tokens)> JoinAsync(int examId, int studentIndex)
    {
        var tokens = new TokenStore();
        var api = new ApiClient(fixture.Server.CreateClient(), tokens);
        await api.FirstLoginAsync(TestAccounts.StudentNumber(studentIndex), TestAccounts.StudentEmail(studentIndex), TestAccounts.StudentPassword);
        var joined = await api.JoinExamAsync(examId);
        var paper = await api.GetPaperAsync(examId);
        return (api, joined.SubmissionId, paper.Questions.Single().ExamQuestionId, tokens);
    }

    private static async Task<StudentCodeRunDto> RunAndWaitAsync(ApiClient api, long submissionId, int examQuestionId, string code)
    {
        var request = await api.RunCodeAsync(submissionId, examQuestionId, code);
        using var gateway = new CodeRunGateway(api, () => submissionId, null, TimeSpan.FromMilliseconds(100));
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(90));
        // [F8] Testler önce gelir; karmaşıklık ölçüm bitince eklenir.
        var run = await gateway.WaitAsync(request.RunId, timeout.Token);
        return run.ComplexityPending ? await gateway.WaitForComplexityAsync(request.RunId, timeout.Token) : run;
    }

    [GccFact]
    public async Task TrialRun_IsMeasured_StoredForInstructor_AndStudentSeesOnlyEstimate()
    {
        var (examId, questionId) = await PublishedExamAsync("F5 ölçüm");
        var (api, submissionId, eqId, tokens) = await JoinAsync(examId, 1);

        var run = await RunAndWaitAsync(api, submissionId, eqId, Square);

        var mine = Assert.IsType<StudentComplexityDto>(run.Complexity);
        Assert.Equal(ComplexityStatus.Estimated, mine.TimeStatus);
        Assert.Equal(ComplexityClass.Constant, mine.TimeClass);
        Assert.Equal(ComplexityClass.Constant, mine.SpaceClass);

        // Öğrenciye beklenen karmaşıklık ve uyum bilgisi gitmez.
        var raw = await RawAsync(tokens, $"api/student/code-runs/{run.Id}");
        Assert.DoesNotContain("matches", raw, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("expected", raw.Replace("expectedOutput", "", StringComparison.OrdinalIgnoreCase), StringComparison.OrdinalIgnoreCase);

        var instructor = await TestAccounts.InstructorAsync(fixture.Server);
        var full = await instructor.GetCodeRunAsync(run.Id);
        var c = Assert.IsType<ComplexityResultDto>(full.Complexity);
        Assert.True(c.TimeMatches);
        Assert.True(c.SpaceMatches);
        Assert.Equal(ComplexityClass.Constant, c.ExpectedTime);
        Assert.NotEmpty(c.Measurements);
        Assert.All(c.Measurements, m => Assert.False(m.TimedOut));

        // Ölçüm girdileri soru başına saklanır; her ölçüm bir girdiye bağlıdır.
        await using var db = fixture.CreateDbContext();
        var inputs = await db.BenchmarkInputs.Where(b => b.QuestionId == questionId).ToListAsync();
        Assert.NotEmpty(inputs);
        Assert.Equal(inputs.Select(i => i.N).Order(), c.Measurements.Select(m => m.N).Distinct().Order());
        Assert.All(inputs, i => Assert.StartsWith($"{i.N}\n", i.InputData));
    }

    [GccFact]
    public async Task SameCode_ReusesMeasurement_AndOtherStudentsUseSameInputs()
    {
        var (examId, questionId) = await PublishedExamAsync("F5 yeniden kullanım");
        var (api1, sub1, eq1, _) = await JoinAsync(examId, 2);
        var (api2, sub2, eq2, _) = await JoinAsync(examId, 3);

        var first = await RunAndWaitAsync(api1, sub1, eq1, Square);
        await using var db = fixture.CreateDbContext();
        var inputCount = await db.BenchmarkInputs.CountAsync(b => b.QuestionId == questionId);
        var firstMeasurements = await db.ComplexityMeasurements.CountAsync(m => m.CodeRunId == first.Id);

        // Aynı kod (başka öğrenci de olsa): yeniden ölçülmez, sonuç ve ham ölçümler kopyalanır; girdiler çoğalmaz.
        var second = await RunAndWaitAsync(api2, sub2, eq2, Square);
        Assert.Equal(first.Complexity, second.Complexity);
        Assert.Equal(firstMeasurements, await db.ComplexityMeasurements.CountAsync(m => m.CodeRunId == second.Id));
        Assert.Equal(inputCount, await db.BenchmarkInputs.CountAsync(b => b.QuestionId == questionId));

        // Farklı kod yeniden ölçülür ama aynı girdileri kullanır.
        var third = await RunAndWaitAsync(api2, sub2, eq2, Square + "\n");
        Assert.NotNull(third.Complexity);
        Assert.Equal(inputCount, await db.BenchmarkInputs.CountAsync(b => b.QuestionId == questionId));
    }

    [GccFact]
    public async Task NoPassingTest_IsNotMeasured_AndStudentScreenSaysWhy()
    {
        var (examId, _) = await PublishedExamAsync("F5 ölçülmez");
        var tokens = new TokenStore();
        var api = new ApiClient(fixture.Server.CreateClient(), tokens);
        await api.FirstLoginAsync(TestAccounts.StudentNumber(4), TestAccounts.StudentEmail(4), TestAccounts.StudentPassword);
        await api.JoinExamAsync(examId);

        var paper = new ExamPaperViewModel(api, null, examId, a => a(), () => { });
        await paper.LoadCommand.ExecuteAsync(null);
        var code = Assert.IsType<CodeQuestionViewModel>(paper.Questions[0]);

        code.CodeText = SquarePlusOne;
        await code.RunCommand.ExecuteAsync(null);
        Assert.Equal("Karmaşıklık ölçülmedi: önce en az bir testin geçmesi gerekir.", code.ComplexityText);

        await using var db = fixture.CreateDbContext();
        Assert.False(await db.ComplexityResults.AnyAsync(r => r.CodeRun!.Answer!.Submission!.ExamId == examId));

        code.CodeText = Square;
        await code.RunCommand.ExecuteAsync(null);

        // [F8] Testler önce görünür, öğrenci beklemeden devam edebilir; tahmin ölçüm bitince aynı yere gelir.
        Assert.True(code.RunCommand.CanExecute(null), "Ölçüm sürerken yeniden çalıştırma engellenmemeli.");
        var deadline = DateTime.UtcNow.AddSeconds(60);
        while (code.ComplexityText?.StartsWith("Karmaşıklık ölçülüyor", StringComparison.Ordinal) == true && DateTime.UtcNow < deadline)
        {
            await Task.Delay(100);
        }

        Assert.Equal("Tahmini karmaşıklık — zaman: O(1), bellek: O(1)", code.ComplexityText);
        Assert.Equal("Karmaşıklık ölçüme dayalı tahmindir.", code.ComplexityNote);
    }

    [GccFact]
    public async Task Validate_ComparesMeasuredWithExpected()
    {
        var api = await TestAccounts.InstructorAsync(fixture.Server);
        var tests = new[] { new TestCaseInput("3\n", "9\n"), new TestCaseInput("5\n", "25\n") };

        var fast = await api.ValidateCodingDraftAsync(new ValidateCodingDraftRequest(
            new CodingSpecInput(null, SingleN, ComplexityClass.Constant, ComplexityClass.Constant), tests, Square));
        var ok = Assert.IsType<ComplexityCheckDto>(fast.Complexity);
        Assert.Equal(ComplexityClass.Constant, ok.TimeClass);
        Assert.True(ok.TimeMatches);
        Assert.True(ok.SpaceMatches);
        Assert.False(string.IsNullOrWhiteSpace(ok.StopReason));

        // Doğru ama O(n) çözüm, O(1) beklenirken uyumlu sayılmamalı (ölçüm gürültülüyse "Belirlenemedi" olabilir).
        var slow = await api.ValidateCodingDraftAsync(new ValidateCodingDraftRequest(
            new CodingSpecInput(null, SingleN, ComplexityClass.Constant, ComplexityClass.Constant), tests, SquareByLoop));
        Assert.True(slow.Passed);
        var c = Assert.IsType<ComplexityCheckDto>(slow.Complexity);
        Assert.NotEqual(true, c.TimeMatches);
        if (c.TimeStatus == ComplexityStatus.Estimated)
        {
            // [F8] Yüklü makinede O(n) ile O(n log n) ölçümle ayrılamayabilir (eğriler çok yakın); ikisi de O(1) değildir.
            Assert.Contains(c.TimeClass, new ComplexityClass?[] { ComplexityClass.Linear, ComplexityClass.Linearithmic });
            Assert.Equal(false, c.TimeMatches);
        }

        // Eğitmen ekranındaki metin.
        Assert.Equal("Zaman: O(1) ✓ beklenen O(1) ile uyumlu",
            CodingQuestionEditorViewModel.DescribeComplexity("Zaman", ComplexityStatus.Estimated, ComplexityClass.Constant, null, true, "", ComplexityOption.All[0]));
        Assert.Equal("Zaman: O(n) ✗ beklenen O(1) değerinden kötü",
            CodingQuestionEditorViewModel.DescribeComplexity("Zaman", ComplexityStatus.Estimated, ComplexityClass.Linear, null, false, "", ComplexityOption.All[0]));
        Assert.Equal("Bellek: Belirlenemedi — Program çok hızlı.",
            CodingQuestionEditorViewModel.DescribeComplexity("Bellek", ComplexityStatus.Undetermined, null, null, null, "Program çok hızlı.", ComplexityOption.All[0]));
    }

    private async Task<string> RawAsync(TokenStore tokens, string path)
    {
        // ApiClient yalnızca tipli yanıt döner; ham JSON için aynı belirteçle düz istek atılır.
        var http = fixture.Server.CreateClient();
        http.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", tokens.Token);
        return await http.GetStringAsync(path);
    }
}
