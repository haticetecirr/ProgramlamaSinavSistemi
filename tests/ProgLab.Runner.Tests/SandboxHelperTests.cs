using ProgLab.Runner.Execution;
using ProgLab.Runner.Sandbox;

namespace ProgLab.Runner.Tests;

public sealed class SandboxHelperTests
{
    private static readonly string Ping = Path.Combine(Environment.SystemDirectory, "PING.EXE");

    // [F8] İşlemci kullanmadan bekleyen program (ping 1 sn aralıkla bekler), duvar saati sınırını geçse de süre aşımı sayılmaz:
    // yüklü bilgisayarda hesap yapmayan programa haksız TLE verilmesin.
    [Fact]
    public async Task IdleProgram_OverWallLimit_IsNotTimedOut_WhenCpuIsLow()
    {
        if (!OperatingSystem.IsWindows() || !File.Exists(Ping)) return;

        var result = await new WindowsJobSandbox().RunAsync(
            new SandboxRequest(Ping, ["-n", "3", "127.0.0.1"], Path.GetTempPath(), []),
            new ExecutionLimits(TimeLimitMs: 500, MemoryLimitKb: 256 * 1024, WallClockGraceMs: 500));

        Assert.False(result.TimedOut, $"Süre: {result.ElapsedMs} ms, işlemci: {result.CpuTimeMs} ms, çıkış {result.ExitCode}");
        Assert.Equal(0, result.ExitCode);
        Assert.True(result.ElapsedMs > 1000, $"Süre: {result.ElapsedMs} ms");
    }

    // Hiç bitmeyen bekleme yine kesilir: en geç sınırın WallClockHardCapFactor katında.
    [Fact]
    public async Task IdleProgram_IsTimedOut_AtHardCap()
    {
        if (!OperatingSystem.IsWindows() || !File.Exists(Ping)) return;

        var result = await new WindowsJobSandbox().RunAsync(
            new SandboxRequest(Ping, ["-n", "60", "127.0.0.1"], Path.GetTempPath(), []),
            new ExecutionLimits(TimeLimitMs: 300, MemoryLimitKb: 256 * 1024, WallClockGraceMs: 200));

        Assert.True(result.TimedOut);
        var cap = 500 * WindowsJobSandbox.WallClockHardCapFactor;
        Assert.InRange(result.ElapsedMs, cap - 100, cap + 5000);
    }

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
