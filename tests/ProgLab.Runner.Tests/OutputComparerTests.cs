using ProgLab.Runner.Execution;
using ProgLab.Runner.Testing;
using ProgLab.Shared.Enums;

namespace ProgLab.Runner.Tests;

public sealed class OutputComparerTests
{
    [Theory]
    [InlineData("1 2 3\n", "1 2 3")]
    [InlineData("1 2 3\n", "1 2 3\r\n")]
    [InlineData("a\nb\n", "a   \nb\t\n\n\n")]
    [InlineData("", "\n\n")]
    public void WhitespaceTolerantDifferences_Match(string expected, string actual)
    {
        Assert.True(OutputComparer.Matches(expected, actual));
    }

    [Theory]
    [InlineData("1 2 3", "1  2 3")]     // satır içi boşluk önemlidir
    [InlineData("1 2 3", " 1 2 3")]     // satır başı boşluk önemlidir
    [InlineData("Evet", "evet")]
    [InlineData("a\nb", "a\n\nb")]      // arada boş satır önemlidir
    [InlineData("3.14", "3.140")]
    public void RealDifferences_DoNotMatch(string expected, string actual)
    {
        Assert.False(OutputComparer.Matches(expected, actual));
    }

    [Theory]
    [InlineData(false, false, false, 0, "ok", TestStatus.Ok)]
    [InlineData(false, false, false, 0, "yanlis", TestStatus.WrongAnswer)]
    [InlineData(true, false, false, 1, "ok", TestStatus.TimeLimitExceeded)]
    [InlineData(true, true, false, 1, "ok", TestStatus.MemoryLimitExceeded)]
    [InlineData(false, false, false, 3, "ok", TestStatus.RuntimeError)]
    [InlineData(false, false, true, 0, "ok", TestStatus.RuntimeError)]
    public void Classify_FollowsDesignTable(bool timedOut, bool memory, bool output, int exitCode, string actual, TestStatus expected)
    {
        var result = new ExecutionResult(exitCode, [], [], 10, 100, timedOut, memory, output);

        Assert.Equal(expected, TestCaseRunner.Classify(result, "ok", actual));
    }
}
