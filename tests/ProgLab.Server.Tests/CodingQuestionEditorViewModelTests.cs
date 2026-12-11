using Microsoft.EntityFrameworkCore;
using ProgLab.InstructorApp.ViewModels;
using ProgLab.Server.Tests.Infrastructure;
using ProgLab.Shared.Enums;

namespace ProgLab.Server.Tests;

/// <summary>[FİNAL] F3: eğitmen uygulamasındaki kod sorusu formunun akışı, gerçek API'ye karşı (pencere açmadan).</summary>
public sealed class CodingQuestionEditorViewModelTests(MigratedDatabaseFixture fixture) : IClassFixture<MigratedDatabaseFixture>
{
    private const string Solution = "#include <stdio.h>\nint main(void) {\n    int n;\n    scanf(\"%d\", &n);\n    printf(\"%d\\n\", n * n);\n    return 0;\n}\n";

    private async Task<(MainWindowViewModel Main, QuestionEditorViewModel Editor)> NewCodingEditorAsync(string title)
    {
        var api = await TestAccounts.InstructorAsync(fixture.Server);
        var main = new MainWindowViewModel(api);
        main.ShowQuestionBankCommand.Execute(null);
        var bank = Assert.IsType<QuestionBankViewModel>(main.CurrentPage);
        await bank.LoadCommand.ExecutionTask!;
        bank.NewQuestionCommand.Execute(null);
        var editor = Assert.IsType<QuestionEditorViewModel>(main.CurrentPage);
        await editor.LoadCommand.ExecutionTask!;

        editor.IsCoding = true;
        editor.Title = title;
        editor.Text = "Sayının karesini yazdırın.";
        return (main, editor);
    }

    private static void FillSquareTests(CodingQuestionEditorViewModel coding, bool withMistake = false)
    {
        coding.TestCases[0].InputData = "3\n";
        coding.TestCases[0].ExpectedOutput = "9\n";
        coding.AddTestCaseCommand.Execute(null);
        coding.TestCases[1].InputData = "5\n";
        coding.TestCases[1].ExpectedOutput = withMistake ? "24\n" : "25\n";
        coding.TestCases[1].IsHidden = true;
    }

    [Fact]
    public void TypeSelection_IsExclusive()
    {
        var editor = new QuestionEditorViewModel(null!, null, _ => { });

        editor.IsCoding = true;
        Assert.True(editor.IsCoding);
        Assert.False(editor.IsMultipleChoice);
        Assert.False(editor.IsClassic);

        editor.IsMultipleChoice = false; // radyo düğmesinin işaretinin kalkması tipi değiştirmez
        Assert.True(editor.IsCoding);
    }

    [Fact]
    public async Task NewCodingQuestion_IsSaved_AndReopensWithSameValues()
    {
        var (main, editor) = await NewCodingEditorAsync("Arayüz kod sorusu");
        var coding = editor.Coding;
        FillSquareTests(coding);
        coding.ExpectedTime = ComplexityOption.All.Single(o => o.Value == ComplexityClass.Constant);
        coding.SelectedTemplate = InputTemplateOption.All.Single(t => t.Value == "SingleN");
        coding.UseCustomWeights = true;
        coding.TestWeight = 60;
        coding.TimeWeight = 20;
        coding.SpaceWeight = 20;
        coding.MemoryLimitMb = 64;

        await editor.SaveCommand.ExecuteAsync(null);
        Assert.Null(editor.ErrorMessage);

        var bank = Assert.IsType<QuestionBankViewModel>(main.CurrentPage);
        await bank.LoadCommand.ExecutionTask!;
        var row = bank.Questions.Single(q => q.Title == "Arayüz kod sorusu");
        Assert.StartsWith("Kod", row.Details);

        bank.SelectedQuestion = row;
        bank.EditQuestionCommand.Execute(null);
        var reopened = Assert.IsType<QuestionEditorViewModel>(main.CurrentPage);
        await reopened.LoadCommand.ExecutionTask!;

        Assert.True(reopened.IsCoding);
        Assert.Equal(2, reopened.Coding.TestCases.Count);
        Assert.True(reopened.Coding.TestCases[1].IsHidden);
        Assert.Equal("25\n", reopened.Coding.TestCases[1].ExpectedOutput);
        Assert.Equal("SingleN", reopened.Coding.SelectedTemplate!.Value);
        Assert.True(reopened.Coding.UseCustomWeights);
        Assert.Equal(60, reopened.Coding.TestWeight);
        Assert.Equal(64, reopened.Coding.MemoryLimitMb);

        await using var db = fixture.CreateDbContext();
        Assert.Equal(65536, await db.CodingSpecs.Where(c => c.QuestionId == row.Question.Id).Select(c => c.MemoryLimitKb).SingleAsync());
    }

    [Fact]
    public async Task MissingExpectedOutput_IsCaughtBeforeSending()
    {
        var (_, editor) = await NewCodingEditorAsync("Eksik çıktı");

        await editor.SaveCommand.ExecuteAsync(null);

        Assert.StartsWith("Her test case'in beklenen çıktısı", editor.ErrorMessage);
    }

    [Fact]
    public async Task CustomWeightsNotSummingTo100_AreCaught()
    {
        var (_, editor) = await NewCodingEditorAsync("Ağırlık hatası");
        FillSquareTests(editor.Coding);
        editor.Coding.UseCustomWeights = true;
        editor.Coding.TestWeight = 50;

        await editor.SaveCommand.ExecuteAsync(null);

        Assert.Equal("Puan ağırlıklarının toplamı 100 olmalıdır.", editor.ErrorMessage);
    }

    [Fact]
    public void RemovingTestCase_Renumbers()
    {
        var coding = new CodingQuestionEditorViewModel(null!);
        coding.AddTestCaseCommand.Execute(null);
        coding.AddTestCaseCommand.Execute(null);

        coding.TestCases[0].RemoveCommand.Execute(null);

        Assert.Equal([1, 2], coding.TestCases.Select(t => t.Number));
    }

    [GccFact]
    public async Task FT06_ValidateButton_ShowsWrongTestCase_ThenPassesAfterFix()
    {
        var (_, editor) = await NewCodingEditorAsync("Doğrula düğmesi");
        var coding = editor.Coding;
        FillSquareTests(coding, withMistake: true);
        coding.SolutionCode = Solution;

        await coding.ValidateCommand.ExecuteAsync(null);

        Assert.False(coding.ValidationPassed);
        Assert.StartsWith("1 test case örnek çözümle geçmedi", coding.ValidationSummary);
        Assert.True(coding.TestCases[0].ResultIsOk);
        Assert.False(coding.TestCases[1].ResultIsOk);
        Assert.Contains("Yanlış çıktı (WA)", coding.TestCases[1].ResultText);
        Assert.Contains("25", coding.TestCases[1].ResultText);

        coding.TestCases[1].ExpectedOutput = "25\n";
        await coding.ValidateCommand.ExecuteAsync(null);

        Assert.True(coding.ValidationPassed);
        Assert.StartsWith("Doğrulandı", coding.ValidationSummary);
    }

    [GccFact]
    public async Task ValidateButton_ShowsCompileErrorsWithLine()
    {
        var (_, editor) = await NewCodingEditorAsync("Derleme hatası");
        FillSquareTests(editor.Coding);
        editor.Coding.SolutionCode = "int main(void) {\n  return x;\n}\n";

        await editor.Coding.ValidateCommand.ExecuteAsync(null);

        Assert.False(editor.Coding.ValidationPassed);
        Assert.Contains(editor.Coding.Diagnostics, d => d.StartsWith("Hata — Satır 2"));
    }
}
