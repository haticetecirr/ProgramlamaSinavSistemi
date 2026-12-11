using ProgLab.InstructorApp.ViewModels;
using ProgLab.Server.CodeRuns;
using ProgLab.Shared.Enums;

namespace ProgLab.Server.Tests;

/// <summary>[F9] Ölçülen ve beklenen karmaşıklığın uyumu (Tasarım 16.6 ve O(n) / O(n log n) ailesi).</summary>
public sealed class ComplexityMatchTests
{
    [Theory]
    [InlineData(ComplexityClass.Linear, ComplexityClass.Linear, true)]
    [InlineData(ComplexityClass.Constant, ComplexityClass.Linear, true)]
    [InlineData(ComplexityClass.Linear, ComplexityClass.Linearithmic, true)]
    // Ölçüm O(n) ile O(n log n)'yi ayıramaz: O(n) beklenirken O(n log n) ölçülmesi öğrenciyi cezalandırmaz.
    [InlineData(ComplexityClass.Linearithmic, ComplexityClass.Linear, true)]
    // Ayrılabilen sınıflar yine ayrılır.
    [InlineData(ComplexityClass.Linear, ComplexityClass.Constant, false)]
    [InlineData(ComplexityClass.Linearithmic, ComplexityClass.Logarithmic, false)]
    [InlineData(ComplexityClass.Quadratic, ComplexityClass.Linear, false)]
    [InlineData(ComplexityClass.Quadratic, ComplexityClass.Linearithmic, false)]
    public void Matches_FollowsDesign_AndTreatsLinearFamilyAsOne(ComplexityClass measured, ComplexityClass expected, bool matches) =>
        Assert.Equal(matches, ComplexityAnalyzer.Matches(measured, expected));

    [Fact]
    public void EditorText_ExplainsLinearFamilyMatch()
    {
        var linear = ComplexityOption.All.Single(o => o.Value == ComplexityClass.Linear);
        Assert.Equal("Zaman: O(n log n) ✓ beklenen O(n) ile uyumlu (R² 0,98) — O(n) ile O(n log n) ölçümle ayrılamadığından uyumlu sayıldı",
            CodingQuestionEditorViewModel.DescribeComplexity("Zaman", ComplexityStatus.Estimated, ComplexityClass.Linearithmic, 0.98m, true, "", linear));
        Assert.Equal("Zaman: O(n) ✓ beklenen O(n) ile uyumlu",
            CodingQuestionEditorViewModel.DescribeComplexity("Zaman", ComplexityStatus.Estimated, ComplexityClass.Linear, null, true, "", linear));
    }
}
