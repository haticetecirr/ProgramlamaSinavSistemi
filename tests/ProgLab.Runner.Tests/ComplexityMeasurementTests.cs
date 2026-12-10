using ProgLab.Runner.Compilation;
using ProgLab.Runner.Complexity;
using ProgLab.Runner.Execution;
using ProgLab.Runner.Sandbox;
using ProgLab.Shared.Enums;
using Xunit.Abstractions;

namespace ProgLab.Runner.Tests;

/// <summary>
/// [F5] FT-11 – FT-14: gerçek C programları derlenip ölçülür. Süre ölçümü bilgisayarın o anki yüküne bağlıdır;
/// bu yüzden her test, beklenen sonucu görene kadar en fazla <see cref="Attempts"/> kez ölçer ve her denemeyi günlüğe yazar.
/// </summary>
[Collection(nameof(ComplexityMeasurementTests))]
public sealed class ComplexityMeasurementTests(ITestOutputHelper output)
{
    private const int Attempts = 3;

    private async Task<(ComplexityEstimate Time, ComplexityEstimate Space)> MeasureUntil(
        string source, string template, Func<ComplexityEstimate, ComplexityEstimate, bool> expected)
    {
        var root = Path.Combine(Path.GetTempPath(), "proglab-complexity-tests");
        var options = GccEnvironment.Options(root);
        var sandbox = ProcessSandbox.ForCurrentPlatform();
        using var work = WorkDirectory.Create(root);
        var compile = await new GccCompiler(options, sandbox).CompileAsync(source, work);
        Assert.True(compile.Ok, compile.CompilerOutput);

        (ComplexityEstimate, ComplexityEstimate) last = default;
        for (var attempt = 1; attempt <= Attempts; attempt++)
        {
            var result = await new BenchmarkRunner(sandbox, options).MeasureAsync(compile.ExecutablePath!, work.Path,
                InputFormat.Parse($$"""{"template":"{{template}}"}"""), timeLimitMs: 2000, memoryLimitKb: 262144);
            var time = ComplexityEstimator.EstimateTime(result.TimePoints);
            var space = ComplexityEstimator.EstimateSpace(result.MemoryPoints);
            output.WriteLine($"Deneme {attempt}: süre {time.Class?.ToString() ?? "Belirlenemedi"} ({time.Reason}); " +
                             $"bellek {space.Class?.ToString() ?? "Belirlenemedi"} ({space.Reason}); durma: {result.StopReason}");
            last = (time, space);
            if (expected(time, space)) break;
        }

        return last;
    }

    [GccFact]
    public async Task FT11_LinearSearch_IsLinearTime_ConstantMemory()
    {
        var (time, space) = await MeasureUntil(ComplexitySamples.LinearSearch, InputFormat.NIntegers,
            (t, s) => t.Class == ComplexityClass.Linear && s.Class == ComplexityClass.Constant);

        Assert.Equal(ComplexityClass.Linear, time.Class);
        Assert.Equal(ComplexityClass.Constant, space.Class);
    }

    [GccFact]
    public async Task FT12_BubbleSort_IsQuadraticTime()
    {
        var (time, _) = await MeasureUntil(ComplexitySamples.BubbleSort, InputFormat.NIntegers,
            (t, _) => t.Class == ComplexityClass.Quadratic);

        Assert.Equal(ComplexityClass.Quadratic, time.Class);
    }

    /// <remarks>
    /// O(n) ile O(n log n) arasındaki fark ölçülen aralıkta katlama başına ~%5'tir; bu, ölçüm gürültüsüyle aynı
    /// büyüklüktedir. Kalibrasyonda birleştirme sıralaması denemelerin yaklaşık yarısında O(n log n), kalanında O(n)
    /// çıktı. Test, tasarımdaki eşleşme kuralını doğrular: ölçülen sınıf beklenen O(n log n)'den kötü olmamalı ve
    /// O(n)'den iyi olmamalıdır. Tahmin edicinin O(n log n)'i tanıdığı, gürültüsüz veriyle
    /// <see cref="ComplexityEstimatorTests.LinearithmicTime_IsLinearithmic"/> testinde doğrulanır.
    /// </remarks>
    [GccFact]
    public async Task FT13_MergeSort_MatchesLinearithmicTime_LinearMemory()
    {
        var (time, space) = await MeasureUntil(ComplexitySamples.MergeSort, InputFormat.NIntegers,
            (t, s) => t.Class == ComplexityClass.Linearithmic && s.Class == ComplexityClass.Linear);

        Assert.Contains(time.Class, new ComplexityClass?[] { ComplexityClass.Linear, ComplexityClass.Linearithmic });
        Assert.Equal(ComplexityClass.Linear, space.Class);
    }

    [GccFact]
    public async Task FT14_NoisyProgram_IsUndetermined()
    {
        var (time, _) = await MeasureUntil(ComplexitySamples.Noisy, InputFormat.SingleN,
            (t, _) => t.Status == ComplexityStatus.Undetermined);

        Assert.Equal(ComplexityStatus.Undetermined, time.Status);
        Assert.Null(time.Class);
    }

    [GccFact]
    public async Task ConstantProgram_IsConstantTime()
    {
        var (time, space) = await MeasureUntil(ComplexitySamples.ConstantFormula, InputFormat.SingleN,
            (t, s) => t.Class == ComplexityClass.Constant && s.Class == ComplexityClass.Constant);

        Assert.Equal(ComplexityClass.Constant, time.Class);
        Assert.Equal(ComplexityClass.Constant, space.Class);
    }
}
