using ProgLab.Runner.Compilation;
using ProgLab.Runner.Complexity;
using ProgLab.Runner.Execution;
using ProgLab.Runner.Sandbox;
using Xunit.Abstractions;

namespace ProgLab.Runner.Tests;

/// <summary>Kalibrasyon: gerçek programların ölçüm noktalarını ve her modelin R²'sini yazdırır (yalnızca elle çalıştırılır).</summary>
public sealed class ComplexityCalibrationTests(ITestOutputHelper output)
{
    [Theory(Skip = "Elle çalıştırılır (kalibrasyon): Skip satırını geçici olarak kaldırıp ayrıntılı günlükle çalıştırın.")]
    [InlineData("LinearSearch", "NIntegers")]
    [InlineData("BubbleSort", "NIntegers")]
    [InlineData("MergeSort", "NIntegers")]
    [InlineData("ConstantFormula", "SingleN")]
    [InlineData("Noisy", "SingleN")]
    public async Task Calibrate(string sample, string template)
    {
        var source = (string)typeof(ComplexitySamples).GetField(sample)!.GetValue(null)!;
        var root = Path.Combine(Path.GetTempPath(), "proglab-calibrate");
        var options = GccEnvironment.Options(root);
        var sandbox = ProcessSandbox.ForCurrentPlatform();
        using var work = WorkDirectory.Create(root);
        var compile = await new GccCompiler(options, sandbox).CompileAsync(source, work);
        Assert.True(compile.Ok, compile.CompilerOutput);

        var result = await new BenchmarkRunner(sandbox, options).MeasureAsync(compile.ExecutablePath!, work.Path,
            InputFormat.Parse($$"""{"template":"{{template}}"}"""), 2000, 262144);

        output.WriteLine($"Durma: {result.StopReason}, taban bellek {result.BaselineMemoryKb} KB");
        foreach (var g in result.Samples.GroupBy(x => x.N).Where(g => g.Key >= 8192))
            output.WriteLine($"  tekrarlar {g.Key}: {string.Join(" ", g.Select(x => $"{x.ExecTimeMs:0.0}"))}");
        foreach (var (label, points, estimate) in new[]
        {
            ("Zaman", result.TimePoints, ComplexityEstimator.EstimateTime(result.TimePoints)),
            ("Bellek", result.MemoryPoints, ComplexityEstimator.EstimateSpace(result.MemoryPoints))
        })
        {
            output.WriteLine($"{label}: {string.Join("  ", points.Select(p => $"{p.N}:{p.Value:0.##}"))}");
            output.WriteLine($"  => {estimate.Status} {estimate.Class} R²={estimate.R2:0.0000} ({estimate.Reason})");
            foreach (var fit in estimate.Fits)
                output.WriteLine($"     {fit.Class,-13} R²={fit.R2:0.00000} a={fit.A:G4} b={fit.B:G4}");
        }
    }
}
