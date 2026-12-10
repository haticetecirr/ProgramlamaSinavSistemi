using System.Net;
using System.Net.Http.Headers;
using Microsoft.EntityFrameworkCore;
using ProgLab.Client.Core;
using ProgLab.Server.Data.Entities;
using ProgLab.Server.Tests.Infrastructure;
using ProgLab.Shared;
using ProgLab.Shared.Dtos;
using ProgLab.Shared.Enums;

namespace ProgLab.Server.Tests;

/// <summary>[FİNAL] F3: kod sorusu, test case'ler ve örnek çözümle doğrulama (FT-05, FT-06).</summary>
public sealed class CodingQuestionApiTests(MigratedDatabaseFixture fixture) : IClassFixture<MigratedDatabaseFixture>
{
    private const string DoubleSolution = "#include <stdio.h>\nint main(void) {\n    long long n;\n    if (scanf(\"%lld\", &n) != 1) return 1;\n    printf(\"%lld\\n\", n * 2);\n    return 0;\n}\n";

    private static readonly CodingSpecInput Spec = new(
        "#include <stdio.h>\nint main(void) {\n    return 0;\n}\n",
        """{ "template": "SingleN", "valueMax": 100 }""",
        ComplexityClass.Constant,
        ComplexityClass.Constant);

    private static TestCaseInput[] FiveTests(int wrongAt = 0) =>
        Enumerable.Range(1, 5)
            .Select(i => new TestCaseInput($"{i}\n", $"{(i == wrongAt ? i * 3 : i * 2)}\n", IsHidden: i >= 4, Weight: i == 5 ? 2.5m : 1m))
            .ToArray();

    private async Task<(ApiClient Api, SaveQuestionRequest Request)> CodingAsync(string title)
    {
        var api = await TestAccounts.InstructorAsync(fixture.Server);
        var categoryId = (await api.GetCategoriesAsync())[0].Id;
        return (api, new SaveQuestionRequest(categoryId, QuestionType.Coding, title, "Sayıyı iki ile çarpan program yazın.", 20, null, null, Spec, FiveTests()));
    }

    [Fact]
    public async Task FT05_CodingQuestionWithFiveTestCases_IsSaved()
    {
        var (api, request) = await CodingAsync("FT05 kod sorusu");

        var created = await api.CreateQuestionAsync(request);

        Assert.Equal(QuestionType.Coding, created.Type);
        Assert.Equal(1, created.VersionNo);
        Assert.NotNull(created.Coding);
        Assert.Equal("""{"template":"SingleN","valueMax":100}""", created.Coding.InputFormat); // tek biçime getirildi
        Assert.Equal(2000, created.Coding.TimeLimitMs);
        Assert.Equal(262144, created.Coding.MemoryLimitKb);
        Assert.Null(created.Coding.TestWeightPct);
        Assert.Equal([1, 2, 3, 4, 5], created.TestCases!.Select(t => (int)t.OrderNo));
        Assert.Equal([false, false, false, true, true], created.TestCases!.Select(t => t.IsHidden));
        Assert.Equal(2.5m, created.TestCases![4].Weight);
        Assert.Empty(created.Options);

        var reloaded = await api.GetQuestionAsync(created.Id);
        Assert.Equal(created.TestCases!.Select(t => t.ExpectedOutput), reloaded.TestCases!.Select(t => t.ExpectedOutput));

        var row = Assert.Single((await api.GetQuestionsAsync(search: "FT05 kod")).Items);
        Assert.Equal(QuestionType.Coding, row.Type);
    }

    [Fact]
    public async Task FT05_LockedCodingQuestion_GetsNewVersion_AndOldTestCasesStay()
    {
        var (api, request) = await CodingAsync("FT05 sürüm");
        var original = await api.CreateQuestionAsync(request);
        await LockAsync(original.Id);

        var changedTests = FiveTests().Take(3).Append(new TestCaseInput("100\n", "200\n", IsHidden: true)).ToList();
        var response = await api.UpdateQuestionAsync(original.Id, request with { TestCases = changedTests, Coding = Spec with { TimeLimitMs = 1000 } });

        Assert.NotNull(response.NewVersionId);
        Assert.Equal(2, response.Question.VersionNo);
        Assert.Equal(4, response.Question.TestCases!.Count);
        Assert.Equal(1000, response.Question.Coding!.TimeLimitMs);

        // Eski sürüm (yayınlanmış sınavın kullandığı) değişmedi.
        var old = await api.GetQuestionAsync(original.Id);
        Assert.False(old.IsCurrent);
        Assert.True(old.IsLocked);
        Assert.Equal(5, old.TestCases!.Count);
        Assert.Equal(2000, old.Coding!.TimeLimitMs);
        Assert.Equal(original.TestCases!.Select(t => t.Id), old.TestCases.Select(t => t.Id));
    }

    [Fact]
    public async Task UnlockedCodingQuestion_IsUpdatedInPlace()
    {
        var (api, request) = await CodingAsync("Yerinde güncelleme");
        var created = await api.CreateQuestionAsync(request);

        var response = await api.UpdateQuestionAsync(created.Id, request with { TestCases = FiveTests().Take(2).ToList() });

        Assert.Null(response.NewVersionId);
        Assert.Equal(created.Id, response.Question.Id);
        Assert.Equal(2, response.Question.TestCases!.Count);
        await using var db = fixture.CreateDbContext();
        Assert.Equal(2, await db.TestCases.CountAsync(t => t.QuestionId == created.Id));
    }

    [Fact]
    public async Task ChangingCodingQuestionToClassic_RemovesSpecAndTestCases()
    {
        var (api, request) = await CodingAsync("Tip değişimi");
        var created = await api.CreateQuestionAsync(request);

        await api.UpdateQuestionAsync(created.Id, request with { Type = QuestionType.Classic, AcceptedAnswers = ["cevap"], Coding = null, TestCases = null });

        await using var db = fixture.CreateDbContext();
        Assert.False(await db.CodingSpecs.AnyAsync(c => c.QuestionId == created.Id));
        Assert.False(await db.TestCases.AnyAsync(t => t.QuestionId == created.Id));
    }

    [Theory]
    [InlineData("spec", ErrorCodes.CodingSpecRequired)]
    [InlineData("tests", ErrorCodes.NoTestCases)]
    [InlineData("weights", ErrorCodes.InvalidCodingSpec)]
    [InlineData("weightsNot100", ErrorCodes.InvalidCodingSpec)]
    [InlineData("template", ErrorCodes.InvalidCodingSpec)]
    [InlineData("json", ErrorCodes.InvalidCodingSpec)]
    [InlineData("range", ErrorCodes.InvalidCodingSpec)]
    [InlineData("timeLimit", ErrorCodes.InvalidCodingSpec)]
    [InlineData("emptyExpected", ErrorCodes.InvalidTestCase)]
    [InlineData("zeroWeight", ErrorCodes.InvalidTestCase)]
    public async Task InvalidCodingQuestion_Returns422_AndIsNotSaved(string problem, string expectedCode)
    {
        var title = $"Geçersiz kod {problem}";
        var (api, request) = await CodingAsync(title);
        request = problem switch
        {
            "spec" => request with { Coding = null },
            "tests" => request with { TestCases = [] },
            "weights" => request with { Coding = Spec with { TestWeightPct = 70, TimeComplexityWeightPct = 30 } },
            "weightsNot100" => request with { Coding = Spec with { TestWeightPct = 70, TimeComplexityWeightPct = 15, SpaceComplexityWeightPct = 10 } },
            "template" => request with { Coding = Spec with { InputFormat = """{"template":"Yok"}""" } },
            "json" => request with { Coding = Spec with { InputFormat = "{bozuk" } },
            "range" => request with { Coding = Spec with { InputFormat = """{"template":"NIntegers","valueMin":5,"valueMax":1}""" } },
            "timeLimit" => request with { Coding = Spec with { TimeLimitMs = 50 } },
            "emptyExpected" => request with { TestCases = [new TestCaseInput("1", "  ")] },
            "zeroWeight" => request with { TestCases = [new TestCaseInput("1", "2", Weight: 0)] },
            _ => throw new ArgumentOutOfRangeException(nameof(problem))
        };

        var error = await Assert.ThrowsAsync<ApiException>(() => api.CreateQuestionAsync(request));

        Assert.Equal(422, error.StatusCode);
        Assert.Equal(expectedCode, error.Code);
        Assert.Equal(0, (await api.GetQuestionsAsync(search: title)).Total);
    }

    [Fact]
    public async Task WeightsSummingTo100_AreAccepted()
    {
        var (api, request) = await CodingAsync("Ağırlık 70/15/15");

        var created = await api.CreateQuestionAsync(request with
        {
            Coding = Spec with { TestWeightPct = 70, TimeComplexityWeightPct = 15, SpaceComplexityWeightPct = 15 }
        });

        Assert.Equal((short)70, created.Coding!.TestWeightPct);
    }

    [Fact]
    public async Task TestCaseEndpoints_ManageUnlockedQuestion()
    {
        var (api, request) = await CodingAsync("Test case uç noktaları");
        var created = await api.CreateQuestionAsync(request);

        var added = await api.AddTestCaseAsync(created.Id, new TestCaseInput("7\n", "14\n", IsHidden: true, Weight: 3));
        Assert.Equal(6, added.OrderNo);

        var updated = await api.UpdateTestCaseAsync(added.Id, new TestCaseInput("8\n", "16\n", IsHidden: false));
        Assert.Equal("16\n", updated.ExpectedOutput);
        Assert.False(updated.IsHidden);

        await api.DeleteTestCaseAsync(created.TestCases![0].Id);
        var list = await api.GetTestCasesAsync(created.Id);
        Assert.Equal(5, list.Count);
        Assert.DoesNotContain(list, t => t.Id == created.TestCases[0].Id);

        var spec = await api.PutCodingSpecAsync(created.Id, Spec with { MemoryLimitKb = 65536 });
        Assert.Equal(65536, spec.MemoryLimitKb);
    }

    [Fact]
    public async Task LastTestCase_CannotBeDeleted()
    {
        var (api, request) = await CodingAsync("Son test case");
        var created = await api.CreateQuestionAsync(request with { TestCases = [new TestCaseInput("1", "2")] });

        var error = await Assert.ThrowsAsync<ApiException>(() => api.DeleteTestCaseAsync(created.TestCases![0].Id));

        Assert.Equal(ErrorCodes.NoTestCases, error.Code);
    }

    [Fact]
    public async Task TestCaseEndpoints_RejectLockedQuestion_With409()
    {
        var (api, request) = await CodingAsync("Kilitli test case");
        var created = await api.CreateQuestionAsync(request);
        await LockAsync(created.Id);

        var add = await Assert.ThrowsAsync<ApiException>(() => api.AddTestCaseAsync(created.Id, new TestCaseInput("1", "2")));
        var update = await Assert.ThrowsAsync<ApiException>(() => api.UpdateTestCaseAsync(created.TestCases![0].Id, new TestCaseInput("1", "3")));
        var delete = await Assert.ThrowsAsync<ApiException>(() => api.DeleteTestCaseAsync(created.TestCases![0].Id));
        var spec = await Assert.ThrowsAsync<ApiException>(() => api.PutCodingSpecAsync(created.Id, Spec));

        Assert.All([add, update, delete, spec], e =>
        {
            Assert.Equal(409, e.StatusCode);
            Assert.Equal(ErrorCodes.QuestionLocked, e.Code);
        });
        Assert.Equal(5, (await api.GetTestCasesAsync(created.Id)).Count);
    }

    [Fact]
    public async Task CodingEndpoints_RejectNonCodingQuestion()
    {
        var api = await TestAccounts.InstructorAsync(fixture.Server);
        var categoryId = (await api.GetCategoriesAsync())[0].Id;
        var classic = await api.CreateQuestionAsync(new SaveQuestionRequest(categoryId, QuestionType.Classic, "Klasik, kod değil", "Metin", 5, null, ["x"]));

        var error = await Assert.ThrowsAsync<ApiException>(() => api.AddTestCaseAsync(classic.Id, new TestCaseInput("1", "2")));

        Assert.Equal(ErrorCodes.NotCodingQuestion, error.Code);
        Assert.Null(classic.TestCases);
        Assert.Null(classic.Coding);
    }

    [Fact]
    public async Task ExamWithCodingQuestion_CannotBePublishedUntilStudentEditorExists()
    {
        var (api, request) = await CodingAsync("Yayın kontrolü");
        var question = await api.CreateQuestionAsync(request);
        var classId = (await api.GetClassesAsync()).First(c => c.Name.Contains("A şubesi")).Id;
        var exam = await api.CreateExamAsync(new SaveExamRequest("Kodlu sınav", null, ExamKind.Exam, classId, 40, null, null));
        await api.ReplaceExamQuestionsAsync(exam.Id, [new ExamQuestionInput(question.Id, 1, null)]);

        var error = await Assert.ThrowsAsync<ApiException>(() => api.PublishExamAsync(exam.Id));

        Assert.Equal(ErrorCodes.CodingNotYetSupportedInExams, error.Code);
        Assert.False((await api.GetQuestionAsync(question.Id)).IsLocked);
    }

    [Fact]
    public async Task Student_CannotReachCodingEndpoints()
    {
        const int student = 20;
        var login = await new ApiClient(fixture.Server.CreateClient()).FirstLoginAsync(TestAccounts.StudentNumber(student), TestAccounts.StudentEmail(student), TestAccounts.StudentPassword);
        using var client = fixture.Server.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", login.Token);

        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("api/questions/1/test-cases")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsync("api/questions/validate-coding", new StringContent("{}", System.Text.Encoding.UTF8, "application/json"))).StatusCode);
    }

    // ---------- FT-06: örnek çözümle doğrulama (gerçek gcc) ----------

    [GccFact]
    public async Task FT06_CorrectSolution_PassesAllTests()
    {
        var api = await TestAccounts.InstructorAsync(fixture.Server);

        var result = await api.ValidateCodingDraftAsync(new ValidateCodingDraftRequest(Spec, FiveTests(), DoubleSolution));

        Assert.True(result.Passed);
        Assert.True(result.CompiledOk);
        Assert.Equal(5, result.Tests.Count);
        Assert.All(result.Tests, t => Assert.Equal(TestStatus.Ok, t.Status));
    }

    [GccFact]
    public async Task FT06_WrongTestCase_IsVisibleBeforePublishing()
    {
        var api = await TestAccounts.InstructorAsync(fixture.Server);

        // 3. test case'in beklenen çıktısı hatalı yazılmış (6 yerine 9).
        var result = await api.ValidateCodingDraftAsync(new ValidateCodingDraftRequest(Spec, FiveTests(wrongAt: 3), DoubleSolution));

        Assert.False(result.Passed);
        var wrong = Assert.Single(result.Tests, t => t.Status != TestStatus.Ok);
        Assert.Equal(3, wrong.OrderNo);
        Assert.Equal(TestStatus.WrongAnswer, wrong.Status);
        Assert.Equal("9\n", wrong.ExpectedOutput);
        Assert.Equal("6", wrong.ActualOutput.Trim());
    }

    [GccFact]
    public async Task SavedQuestion_CanBeValidated_IncludingHiddenTests()
    {
        var (api, request) = await CodingAsync("Kayıtlı doğrulama");
        var created = await api.CreateQuestionAsync(request with { TestCases = FiveTests(wrongAt: 5) });

        var result = await api.ValidateQuestionSolutionAsync(created.Id, DoubleSolution);

        Assert.False(result.Passed);
        var wrong = Assert.Single(result.Tests, t => t.Status != TestStatus.Ok);
        Assert.Equal(5, wrong.OrderNo);
        Assert.True(wrong.IsHidden); // eğitmen gizli testin sonucunu da görür
    }

    [GccFact]
    public async Task SolutionWithCompileError_ShowsDiagnostics()
    {
        var api = await TestAccounts.InstructorAsync(fixture.Server);

        var result = await api.ValidateCodingDraftAsync(new ValidateCodingDraftRequest(Spec, FiveTests(), "int main(void) {\n  int x = ;\n}\n"));

        Assert.False(result.Passed);
        Assert.False(result.CompiledOk);
        Assert.Contains(result.Diagnostics, d => d.Severity == DiagnosticSeverity.Error && d.Line == 2);
        Assert.Empty(result.Tests);
    }

    [Fact]
    public async Task SolutionWithForbiddenCall_IsRejectedBeforeCompiling()
    {
        var api = await TestAccounts.InstructorAsync(fixture.Server);

        var result = await api.ValidateCodingDraftAsync(new ValidateCodingDraftRequest(Spec, FiveTests(),
            "#include <stdlib.h>\nint main(void) {\n  system(\"dir\");\n  return 0;\n}\n"));

        Assert.False(result.Passed);
        Assert.Null(result.CompiledOk);
        var finding = Assert.Single(result.ScanFindings);
        Assert.Equal(3, finding.Line);
    }

    private async Task LockAsync(int questionId)
    {
        await using var db = fixture.CreateDbContext();
        var now = DateTimeOffset.UtcNow;
        db.Exams.Add(new Exam
        {
            Title = "Kod kilit sınavı",
            Kind = ExamKind.Exam,
            ClassId = await db.Classes.Select(c => c.Id).FirstAsync(),
            DurationMinutes = 10,
            CreatedBy = await db.Users.Where(u => u.Role == UserRole.Instructor).Select(u => u.Id).FirstAsync(),
            CreatedAt = now,
            UpdatedAt = now,
            Questions = [new ExamQuestion { QuestionId = questionId, OrderNo = 1, Points = 20 }]
        });
        (await db.Questions.SingleAsync(q => q.Id == questionId)).IsLocked = true;
        await db.SaveChangesAsync();
    }
}
