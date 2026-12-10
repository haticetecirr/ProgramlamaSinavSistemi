using ProgLab.Runner.Execution;
using ProgLab.Runner.Sandbox;

namespace ProgLab.Runner.Tests;

public sealed class SandboxHelperTests
{
    [Fact]
    public async Task Measurement_WaitsForRunningJobs_AndBlocksNewOnes()
    {
        var gate = new ConcurrencyGate(2);
        var job = await gate.EnterJobAsync();

        var measurement = gate.EnterMeasurementAsync();
        await Task.Delay(100);
        Assert.False(measurement.IsCompleted);

        job.Dispose();
        using (await measurement)
        {
            var blocked = gate.EnterJobAsync();
            await Task.Delay(100);
            Assert.False(blocked.IsCompleted);
            (await measurement).Dispose();
            (await blocked).Dispose();
        }
    }

    [Fact]
    public void WorkDirectory_IsDeletedOnDispose()
    {
        var root = Path.Combine(Path.GetTempPath(), "proglab-runner-tests", Guid.NewGuid().ToString("N"));
        string path;
        using (var work = WorkDirectory.Create(root))
        {
            path = work.Path;
            File.WriteAllText(work.PathOf("main.c"), "int main(void){return 0;}");
            Assert.True(File.Exists(Path.Combine(path, "main.c")));
        }

        Assert.False(Directory.Exists(path));
        Directory.Delete(root);
    }

    [Fact]
    public void DefaultParallelism_LeavesTwoCoresFree()
    {
        Assert.Equal(Math.Max(1, Environment.ProcessorCount - 2), new RunnerOptions().EffectiveParallelJobs);
    }

    [Theory]
    [InlineData(new[] { "a" }, "prog a")]
    [InlineData(new[] { "iki kelime" }, "prog \"iki kelime\"")]
    [InlineData(new[] { "say \"merhaba\"" }, "prog \"say \\\"merhaba\\\"\"")]
    [InlineData(new[] { @"C:\yol\ " }, "prog \"C:\\yol\\ \"")]
    [InlineData(new[] { @"son\" }, @"prog son\")]
    public void WindowsCommandLine_IsQuotedSafely(string[] arguments, string expected)
    {
        if (!OperatingSystem.IsWindows()) return;
        Assert.Equal(expected, WindowsJobSandbox.BuildCommandLine("prog", arguments));
    }
}
