using System.Net.Http.Headers;
using Microsoft.EntityFrameworkCore;
using ProgLab.Client.Core;
using ProgLab.Server.Tests.Infrastructure;
using ProgLab.Shared;
using ProgLab.Shared.Dtos;
using ProgLab.Shared.Enums;
using ProgLab.StudentApp.ViewModels;

namespace ProgLab.Server.Tests;

/// <summary>
/// [FİNAL] F4: öğrencinin deneme çalıştırması, deneme hakkı ve teslimde resmi değerlendirme (FT-07 – FT-10).
/// Gerçek gcc ve gerçek sandbox ile çalışır; gcc yoksa atlanır.
/// </summary>
public sealed class CodeRunApiTests(MigratedDatabaseFixture fixture) : IClassFixture<MigratedDatabaseFixture>
{
    // Gizli testin girdisi ve çıktısı öğrenciye giden hiçbir yanıtta geçmemeli; bu yüzden ayırt edici değerler.
    private const string HiddenInput = "7777\n";
    private const string HiddenExpected = "60481729\n";

    private const string Square = "#include <stdio.h>\nint main(void) {\n    long long n;\n    if (scanf(\"%lld\", &n) != 1) return 1;\n    printf(\"%lld\\n\", n * n);\n    return 0;\n}\n";
    private const string SquarePlusOne = "#include <stdio.h>\nint main(void) {\n    long long n;\n    scanf(\"%lld\", &n);\n    printf(\"%lld\\n\", n * n + 1);\n    return 0;\n}\n";
    // Açık testleri geçer, büyük sayıda (gizli test) yanlış: kısmi puan.
    private const string SmallOnly = "#include <stdio.h>\nint main(void) {\n    long long n;\n    scanf(\"%lld\", &n);\n    printf(\"%lld\\n\", n < 100 ? n * n : 0);\n    return 0;\n}\n";
    private const string CompileError = "#include <stdio.h>\nint main(void) {\n    printf(\"%d\\n\", x);\n    return 0;\n}\n";
    private const string Forbidden = "#include <stdlib.h>\nint main(void) {\n    system(\"dir\");\n    return 0;\n}\n";

    private sealed record StudentSession(ApiClient Api, TokenStore Tokens, long SubmissionId, int ExamQuestionId, StudentPaperDto Paper);

    private async Task<int> PublishedExamAsync(string title, int? maxRuns)
    {
        var api = await TestAccounts.InstructorAsync(fixture.Server);
        var categoryId = (await api.GetCategoriesAsync())[0].Id;
        var question = await api.CreateQuestionAsync(new SaveQuestionRequest(
            categoryId, QuestionType.Coding, title, "Okunan sayının karesini yazdırın.", 10, null, null,
            new CodingSpecInput("#include <stdio.h>\n\nint main(void) {\n    \n    return 0;\n}\n", """{ "template": "SingleN", "valueMax": 1000 }""",
                ComplexityClass.Constant, ComplexityClass.Constant),
            [
                new TestCaseInput("3\n", "9\n"),
                new TestCaseInput("5\n", "25\n"),
                new TestCaseInput(HiddenInput, HiddenExpected, IsHidden: true, Weight: 2m)
            ]));

        var classId = (await api.GetClassesAsync()).First(c => c.Name.Contains("A şubesi")).Id;
        var exam = await api.CreateExamAsync(new SaveExamRequest(title, null, ExamKind.Exam, classId, 40, null, null, MaxCodeRuns: maxRuns));
        await api.ReplaceExamQuestionsAsync(exam.Id, [new ExamQuestionInput(question.Id, 1, null)]);
        await api.PublishExamAsync(exam.Id);
        return exam.Id;
    }

    private async Task<StudentSession> JoinAsync(int examId, int studentIndex)
    {
        var tokens = new TokenStore();
        var api = new ApiClient(fixture.Server.CreateClient(), tokens);
        await api.FirstLoginAsync(TestAccounts.StudentNumber(studentIndex), TestAccounts.StudentEmail(studentIndex), TestAccounts.StudentPassword);
        var joined = await api.JoinExamAsync(examId);
        var paper = await api.GetPaperAsync(examId);
        return new StudentSession(api, tokens, joined.SubmissionId, paper.Questions.Single().ExamQuestionId, paper);
    }

    private static async Task<StudentCodeRunDto> RunAndWaitAsync(StudentSession s, string code)
    {
        var request = await s.Api.RunCodeAsync(s.SubmissionId, s.ExamQuestionId, code);
        using var gateway = new CodeRunGateway(s.Api, () => s.SubmissionId, null, TimeSpan.FromMilliseconds(100));
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        return await gateway.WaitAsync(request.RunId, timeout.Token);
    }

    private async Task<string> RawGetAsync(TokenStore tokens, string path)
    {
        var http = fixture.Server.CreateClient();
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokens.Token);
        return await http.GetStringAsync(path);
    }

    [Fact]
    public async Task Paper_ShowsOpenTestsAndRunLimit_ButNotHiddenTests()
    {
        var examId = await PublishedExamAsync("Kâğıtta kod sorusu", maxRuns: 3);
        var s = await JoinAsync(examId, 1);

        var coding = Assert.IsType<StudentCodingDto>(s.Paper.Questions[0].Coding);
        Assert.Equal(QuestionType.Coding, s.Paper.Questions[0].Type);
        Assert.Equal(2, coding.OpenTests.Count);
        Assert.Equal("9\n", coding.OpenTests[0].ExpectedOutput);
        Assert.Equal(1, coding.HiddenTestCount);
        Assert.Equal(3, coding.MaxRuns);
        Assert.Equal(0, coding.RunsUsed);
        Assert.StartsWith("#include <stdio.h>", coding.StarterCode);

        var raw = await RawGetAsync(s.Tokens, $"api/student/exams/{examId}/paper");
        Assert.DoesNotContain("7777", raw);
        Assert.DoesNotContain("60481729", raw);
        Assert.DoesNotContain("expectedTime", raw, StringComparison.OrdinalIgnoreCase);
    }

    [GccFact]
    public async Task FT07_CorrectSolution_OpenTestsOk_HiddenDetailsNeverSent()
    {
        var examId = await PublishedExamAsync("FT07", maxRuns: null);
        var s = await JoinAsync(examId, 2);

        var run = await RunAndWaitAsync(s, Square);

        Assert.Equal(RunStatus.Done, run.Status);
        Assert.Equal(RunKind.Trial, run.Kind);
        Assert.True(run.CompiledOk);
        Assert.Equal(2, run.Tests.Count);
        Assert.All(run.Tests, t => Assert.Equal(TestStatus.Ok, t.Status));
        Assert.Equal(1, run.RunsUsed);

        var raw = await RawGetAsync(s.Tokens, $"api/student/code-runs/{run.Id}");
        Assert.DoesNotContain("7777", raw);
        Assert.DoesNotContain("60481729", raw);

        // Deneme gizli testi hiç çalıştırmaz; kod cevaba da kaydedilmiştir.
        await using var db = fixture.CreateDbContext();
        Assert.Equal(2, await db.TestResults.CountAsync(t => t.CodeRunId == run.Id));
        Assert.Equal(Square, await db.Answers.Where(a => a.SubmissionId == s.SubmissionId).Select(a => a.CodeText).SingleAsync());
    }

    [GccFact]
    public async Task FT08_WrongOutput_ShowsExpectedAndActual()
    {
        var examId = await PublishedExamAsync("FT08", maxRuns: null);
        var s = await JoinAsync(examId, 3);

        var run = await RunAndWaitAsync(s, SquarePlusOne);

        var first = run.Tests[0];
        Assert.Equal(TestStatus.WrongAnswer, first.Status);
        Assert.Equal("3\n", first.InputData);
        Assert.Equal("9\n", first.ExpectedOutput);
        Assert.Equal("10", first.ActualOutput!.Trim());
    }

    [GccFact]
    public async Task FT09_RunLimit_OnlyCompiledRunsCount()
    {
        var examId = await PublishedExamAsync("FT09", maxRuns: 2);
        var s = await JoinAsync(examId, 4);

        var compileError = await RunAndWaitAsync(s, CompileError);
        Assert.False(compileError.CompiledOk);
        Assert.Equal(0, compileError.RunsUsed);
        Assert.Contains(compileError.Diagnostics, d => d.Line == 3 && d.Severity == DiagnosticSeverity.Error);

        var forbidden = await RunAndWaitAsync(s, Forbidden);
        Assert.True(forbidden.ScanRejected);
        Assert.Equal(0, forbidden.RunsUsed);
        Assert.Contains(forbidden.Diagnostics, d => d.Line == 3);

        Assert.Equal(1, (await RunAndWaitAsync(s, SquarePlusOne)).RunsUsed);
        Assert.Equal(2, (await RunAndWaitAsync(s, Square)).RunsUsed);

        var error = await Assert.ThrowsAsync<ApiException>(() => s.Api.RunCodeAsync(s.SubmissionId, s.ExamQuestionId, Square));
        Assert.Equal(409, error.StatusCode);
        Assert.Equal(ErrorCodes.RunLimit, error.Code);

        // Hak dolsa da kod kaydedilmeye devam eder.
        await s.Api.SaveAnswerAsync(s.SubmissionId, s.ExamQuestionId, new SaveAnswerRequest(null, null, Square + "// son\n"));
        var paper = await s.Api.GetPaperAsync(examId);
        Assert.Equal(2, paper.Questions[0].Coding!.RunsUsed);
        Assert.EndsWith("// son\n", paper.Answers.Single().CodeText);
    }

    [GccFact]
    public async Task FT10_TimeUp_GradesLastSavedCode_WithHiddenTests()
    {
        var examId = await PublishedExamAsync("FT10", maxRuns: 1);
        var full = await JoinAsync(examId, 5);
        var partial = await JoinAsync(examId, 6);
        var empty = await JoinAsync(examId, 7);
        var submitted = await JoinAsync(examId, 8);

        // Hiç çalıştırmadan yalnızca kaydedilen kod da değerlendirilir.
        await full.Api.SaveAnswerAsync(full.SubmissionId, full.ExamQuestionId, new SaveAnswerRequest(null, null, SquarePlusOne));
        await full.Api.SaveAnswerAsync(full.SubmissionId, full.ExamQuestionId, new SaveAnswerRequest(null, null, Square));
        await partial.Api.SaveAnswerAsync(partial.SubmissionId, partial.ExamQuestionId, new SaveAnswerRequest(null, null, SmallOnly));
        await submitted.Api.SaveAnswerAsync(submitted.SubmissionId, submitted.ExamQuestionId, new SaveAnswerRequest(null, null, Square));
        await submitted.Api.SubmitAsync(submitted.SubmissionId);

        var instructor = await TestAccounts.InstructorAsync(fixture.Server);
        await instructor.EndExamAsync(examId);

        var scores = await WaitForScoresAsync(examId, 4);

        Assert.Equal(10m, scores[full.SubmissionId]);
        // [F6] 10 × (70 × 2/4 + 15 + 15) / 100: gizli test (ağırlık 2) geçmedi; karmaşıklık (O(1)) beklenenle uyumlu.
        Assert.Equal(6.5m, scores[partial.SubmissionId]);
        Assert.Equal(0m, scores[empty.SubmissionId]);
        Assert.Equal(10m, scores[submitted.SubmissionId]);

        await using var db = fixture.CreateDbContext();
        var official = await db.CodeRuns.Where(r => r.Answer!.SubmissionId == full.SubmissionId && r.Kind == RunKind.Official).SingleAsync();
        Assert.Equal(Square, official.CodeSnapshot);
        Assert.Equal(3, await db.TestResults.CountAsync(t => t.CodeRunId == official.Id));
        Assert.False(await db.CodeRuns.AnyAsync(r => r.Answer!.SubmissionId == empty.SubmissionId));

        // Eğitmen tam sonucu görür (gizli test dahil).
        var detail = await instructor.GetCodeRunAsync(official.Id);
        Assert.Equal(3, detail.Tests.Count);
        Assert.Contains(detail.Tests, t => t.IsHidden && t.Status == TestStatus.Ok && t.Weight == 2m);
    }

    [GccFact]
    public async Task StudentCannotReadAnotherStudentsRun_OrRunAfterTimeUp()
    {
        var examId = await PublishedExamAsync("Sahiplik", maxRuns: null);
        var owner = await JoinAsync(examId, 9);
        var other = await JoinAsync(examId, 10);
        var run = await RunAndWaitAsync(owner, Square);

        var forbidden = await Assert.ThrowsAsync<ApiException>(() => other.Api.GetStudentCodeRunAsync(run.Id));
        Assert.Equal(403, forbidden.StatusCode);

        await (await TestAccounts.InstructorAsync(fixture.Server)).EndExamAsync(examId);
        var closed = await Assert.ThrowsAsync<ApiException>(() => owner.Api.RunCodeAsync(owner.SubmissionId, owner.ExamQuestionId, Square));
        Assert.Equal(409, closed.StatusCode);
    }

    [Fact]
    public async Task MaxCodeRuns_OutOfRange_IsRejected()
    {
        var api = await TestAccounts.InstructorAsync(fixture.Server);
        var classId = (await api.GetClassesAsync())[0].Id;

        var error = await Assert.ThrowsAsync<ApiException>(() =>
            api.CreateExamAsync(new SaveExamRequest("Hak 0", null, ExamKind.Exam, classId, 40, null, null, MaxCodeRuns: 0)));

        Assert.Equal(ErrorCodes.InvalidMaxCodeRuns, error.Code);
        var saved = await api.CreateExamAsync(new SaveExamRequest("Hak 5", null, ExamKind.Exam, classId, 40, null, null, MaxCodeRuns: 5));
        Assert.Equal(5, saved.MaxCodeRuns);
    }

    [GccFact]
    public async Task StudentScreen_RunsCode_AndShowsResults()
    {
        var examId = await PublishedExamAsync("Öğrenci ekranı", maxRuns: 2);
        var tokens = new TokenStore();
        var api = new ApiClient(fixture.Server.CreateClient(), tokens);
        await api.FirstLoginAsync(TestAccounts.StudentNumber(11), TestAccounts.StudentEmail(11), TestAccounts.StudentPassword);
        await api.JoinExamAsync(examId);

        var paper = new ExamPaperViewModel(api, null, examId, a => a(), () => { });
        await paper.LoadCommand.ExecuteAsync(null);
        var code = Assert.IsType<CodeQuestionViewModel>(paper.Questions[0]);
        Assert.False(code.IsAnswered); // başlangıç kodu cevap sayılmaz
        Assert.Equal("Deneme hakkı: 2 / 2 kaldı (derlenemeyen deneme haktan düşmez)", code.RunsText);

        code.CodeText = CompileError;
        Assert.True(code.IsAnswered);
        await code.RunCommand.ExecuteAsync(null);
        Assert.False(code.ResultIsOk);
        Assert.StartsWith("Derleme hatası", code.ResultSummary);
        Assert.Contains(code.Markers, m => m.Line == 3 && m.IsError);
        Assert.Contains(code.Diagnostics, d => d.StartsWith("Hata — Satır 3"));

        code.CodeText = SquarePlusOne;
        await code.RunCommand.ExecuteAsync(null);
        Assert.Equal("Açık testlerden 0/2 geçti.", code.ResultSummary);
        // Hata işareti kalkar; MinGW'nin %lld uyarısı (sarı) gösterilmeye devam edebilir.
        Assert.DoesNotContain(code.Markers, m => m.IsError);
        Assert.True(code.TestResults[0].HasDetails);
        Assert.Equal("10\n", code.TestResults[0].Actual);

        code.CodeText = Square;
        await code.RunCommand.ExecuteAsync(null);
        Assert.True(code.ResultIsOk);
        Assert.Equal("Açık testlerin tamamı geçti (2/2).", code.ResultSummary);
        Assert.False(code.HasRunsLeft);
        Assert.False(code.RunCommand.CanExecute(null));

        // Ekran yeniden açılınca kod ve son sonuç geri gelir.
        var reopened = new ExamPaperViewModel(api, null, examId, a => a(), () => { });
        await reopened.LoadCommand.ExecuteAsync(null);
        var again = Assert.IsType<CodeQuestionViewModel>(reopened.Questions[0]);
        Assert.Equal(Square, again.CodeText);
        Assert.Equal("Açık testlerin tamamı geçti (2/2).", again.ResultSummary);
        Assert.Equal(1, reopened.AnsweredCount);
    }

    /// <summary>Resmi çalıştırmalar arka planda biter; gönderim puanları gelene kadar beklenir.</summary>
    private async Task<Dictionary<long, decimal>> WaitForScoresAsync(int examId, int expectedCount)
    {
        var deadline = DateTime.UtcNow.AddSeconds(90);
        while (true)
        {
            await using var db = fixture.CreateDbContext();
            var pending = await db.CodeRuns.AnyAsync(r => r.Answer!.Submission!.ExamId == examId && r.Kind == RunKind.Official
                && (r.Status == RunStatus.Queued || r.Status == RunStatus.Running))
                || await db.CodeRuns.AnyAsync(r => r.Answer!.Submission!.ExamId == examId && r.Status == RunStatus.Done && r.CompiledOk == true
                && r.ComplexityResult == null && r.TestResults.Any(t => t.Status == TestStatus.Ok));
            var scores = await db.Submissions.Where(s => s.ExamId == examId && s.TotalScore != null)
                .ToDictionaryAsync(s => s.Id, s => s.TotalScore!.Value);
            // Çalıştırmanın bitişi ve yeniden puanlama aynı işlemde kaydedilir; bekleyen yoksa puanlar kesindir.
            if (!pending && scores.Count == expectedCount)
            {
                return scores;
            }

            Assert.True(DateTime.UtcNow < deadline, "Resmi değerlendirme zamanında bitmedi.");
            await Task.Delay(200);
        }
    }
}
