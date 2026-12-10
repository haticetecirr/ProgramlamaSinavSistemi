using ProgLab.Runner;
using ProgLab.Server.Data.Entities;
using ProgLab.Server.Grading;
using ProgLab.Shared.Enums;

namespace ProgLab.Server.Tests;

/// <summary>
/// [F6] FT-15 ve FT-16'nın formül kısmı: puan = P × (w_test × t + w_zaman × K_z + w_bellek × K_b) / 100.
/// Kararlar: K1 varsayılan 70/15/15, K3 beklenenden kötü = 0.
/// </summary>
public sealed class CodingGraderTests
{
    private static readonly CodingGrader Grader = new(new RunnerOptions());

    // Dört test: ağırlıklar 1, 1, 1, 1.
    private static ExamQuestion Question(short? test = null, short? time = null, short? space = null) => new()
    {
        Points = 10,
        Question = new Question
        {
            Title = "Kod",
            Text = "Kod",
            Type = QuestionType.Coding,
            CodingSpec = new CodingSpec
            {
                InputFormat = """{"template":"NIntegers"}""",
                ExpectedTimeComplexity = ComplexityClass.Linear,
                ExpectedSpaceComplexity = ComplexityClass.Constant,
                TestWeightPct = test,
                TimeComplexityWeightPct = time,
                SpaceComplexityWeightPct = space
            },
            TestCases = Enumerable.Range(1, 4).Select(i => new TestCase { Id = i, OrderNo = (short)i, InputData = "", ExpectedOutput = "", Weight = 1 }).ToList()
        }
    };

    private static CodeRun Run(int passedTests, bool? timeMatches, bool? spaceMatches, RunStatus status = RunStatus.Done, bool compiled = true,
        bool? timeDecision = null, bool? spaceDecision = null, bool measured = true) => new()
    {
        CodeSnapshot = "",
        CodeHash = "",
        Kind = RunKind.Official,
        Status = status,
        CompiledOk = compiled,
        TestResults = Enumerable.Range(1, 4)
            .Select(i => new TestResult { TestCaseId = i, Status = i <= passedTests ? TestStatus.Ok : TestStatus.WrongAnswer })
            .ToList(),
        ComplexityResult = measured
            ? new ComplexityResult
            {
                TimeStatus = timeMatches is null ? ComplexityStatus.Undetermined : ComplexityStatus.Estimated,
                TimeMatches = timeMatches,
                SpaceStatus = spaceMatches is null ? ComplexityStatus.Undetermined : ComplexityStatus.Estimated,
                SpaceMatches = spaceMatches,
                InstructorTimeDecision = timeDecision,
                InstructorSpaceDecision = spaceDecision
            }
            : null
    };

    [Fact]
    public void DefaultWeights_Are70_15_15()
    {
        Assert.Equal(new CodingWeights(70, 15, 15), Grader.WeightsFor(Question().Question!.CodingSpec));
    }

    [Fact]
    public void AllTestsAndBothComplexitiesMatch_IsFullScore()
    {
        Assert.Equal(new GradeResult(10m), Grader.Grade(Question(), Run(4, true, true)));
    }

    [Theory]
    // FT-15: 3/4 test, zaman uyumlu, bellek beklenenden kötü (K3: 0).
    [InlineData(null, null, null, 6.75)]   // varsayılan 70/15/15 → 10 × (70×0,75 + 15) / 100
    [InlineData((short)70, (short)15, (short)15, 6.75)]
    [InlineData((short)50, (short)25, (short)25, 6.25)]   // 10 × (50×0,75 + 25) / 100
    [InlineData((short)100, (short)0, (short)0, 7.5)]
    public void Ft15_ScoreFollowsWeights(short? test, short? time, short? space, double expected)
    {
        var result = Grader.Grade(Question(test, time, space), Run(3, timeMatches: true, spaceMatches: false));

        Assert.Equal((decimal)expected, result.Score);
        Assert.False(result.IsProvisional);
    }

    [Fact]
    public void Ft16_Undetermined_IsProvisional_UntilInstructorDecides()
    {
        var question = Question();

        var waiting = Grader.Grade(question, Run(4, timeMatches: null, spaceMatches: true));
        Assert.Equal(new GradeResult(8.5m, IsProvisional: true), waiting);   // zaman payı karar bekliyor

        Assert.Equal(new GradeResult(10m), Grader.Grade(question, Run(4, null, true, timeDecision: true)));
        Assert.Equal(new GradeResult(8.5m), Grader.Grade(question, Run(4, null, true, timeDecision: false)));
    }

    [Fact]
    public void InstructorDecision_OverridesMeasurement()
    {
        // Ölçüm O(n log n) dedi (O(n) beklenirken uyumsuz) ama eğitmen uyumlu saydı.
        Assert.Equal(10m, Grader.Grade(Question(), Run(4, false, true, timeDecision: true)).Score);
        Assert.Equal(8.5m, Grader.Grade(Question(), Run(4, true, true, spaceDecision: false)).Score);
    }

    [Fact]
    public void ZeroWeight_Undetermined_IsNotProvisional()
    {
        var result = Grader.Grade(Question(85, 0, 15), Run(4, timeMatches: null, spaceMatches: true));
        Assert.Equal(new GradeResult(10m), result);
    }

    [Fact]
    public void NoPassingTest_IsZero_AndFinal()
    {
        Assert.Equal(GradeResult.Zero(), Grader.Grade(Question(), Run(0, null, null, measured: false)));
    }

    [Fact]
    public void PassingTests_ButNoMeasurement_IsProvisional()
    {
        Assert.Equal(new GradeResult(7m, IsProvisional: true), Grader.Grade(Question(), Run(4, null, null, measured: false)));
    }

    [Fact]
    public void PendingRun_IsZero_AndProvisional_CompileErrorIsZero_AndFinal()
    {
        Assert.Equal(new GradeResult(0m, IsProvisional: true), Grader.Grade(Question(), Run(0, null, null, status: RunStatus.Queued)));
        Assert.Equal(GradeResult.Zero(), Grader.Grade(Question(), Run(0, null, null, compiled: false)));
        Assert.Equal(GradeResult.Zero(), Grader.Grade(Question(), null));
    }
}
