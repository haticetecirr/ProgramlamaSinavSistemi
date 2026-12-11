using ProgLab.Runner.Complexity;
using ProgLab.Shared.Enums;

namespace ProgLab.Runner.Tests;

/// <summary>[F5] Tahmin edicinin, şekli bilinen yapay ölçümlerle (gerçek çalıştırma olmadan) davranışı.</summary>
public sealed class ComplexityEstimatorTests
{
    // [F7] Süre bütçesi küçük n'lerde bittiyse düz görünen ölçüm "sabit" sayılmaz.
    private static BenchmarkResult Benchmark(int maxN, Func<int, double> ms, bool reachedSizeLimit, string stop)
    {
        var samples = new List<BenchmarkSample>();
        for (var n = 16; n <= maxN; n *= 2)
        {
            samples.Add(new BenchmarkSample(n, 1, ms(n), 1000, false, false));
        }

        return new BenchmarkResult([], samples, stop, reachedSizeLimit);
    }

    [Fact]
    public void FlatMeasurement_IsConstant_OnlyWhenFullRangeWasMeasured()
    {
        var full = ComplexityEstimator.Estimate(Benchmark(1 << 24, _ => 3, true, "n üst sınırına ulaşıldı"));
        Assert.Equal(ComplexityClass.Constant, full.Time.Class);
        Assert.Equal(ComplexityClass.Constant, full.Space.Class);

        var cut = ComplexityEstimator.Estimate(Benchmark(1024, _ => 3, false, "süre bütçesi doldu"));
        Assert.Equal(ComplexityStatus.Undetermined, cut.Time.Status);
        Assert.Equal(ComplexityStatus.Undetermined, cut.Space.Status);
        Assert.Contains("süre bütçesi doldu", cut.Time.Reason);
    }

    [Fact]
    public void GrowingMeasurement_IsKept_EvenWhenBudgetStoppedIt()
    {
        var cut = ComplexityEstimator.Estimate(Benchmark(1 << 20, n => 3 + 0.0002 * n, false, "süre bütçesi doldu"));
        Assert.Equal(ComplexityClass.Linear, cut.Time.Class);
    }

    private const double StartupMs = 3.5;

    // Gerçek ölçümlere benzer, belirlenimci küçük sapma (±%4).
    private static double Jitter(int i) => 1 + 0.04 * Math.Sin(i * 2.3);

    private static List<ComplexityPoint> Series(int maxN, Func<double, double> work, bool jitter = true)
    {
        var points = new List<ComplexityPoint>();
        var i = 0;
        for (var n = 16; n <= maxN; n *= 2, i++)
        {
            var y = StartupMs + work(n);
            points.Add(new ComplexityPoint(n, jitter ? y * Jitter(i) : y));
        }

        return points;
    }

    [Fact]
    public void FlatTime_IsConstant()
    {
        var estimate = ComplexityEstimator.EstimateTime(Series(1 << 24, _ => 0));
        Assert.Equal(ComplexityStatus.Estimated, estimate.Status);
        Assert.Equal(ComplexityClass.Constant, estimate.Class);
    }

    [Fact]
    public void LinearTime_IsLinear()
    {
        var estimate = ComplexityEstimator.EstimateTime(Series(1 << 20, n => 0.0002 * n));
        Assert.Equal(ComplexityClass.Linear, estimate.Class);
        Assert.True(estimate.R2 >= ComplexityEstimator.MinR2);
    }

    [Fact]
    public void LinearithmicTime_IsLinearithmic()
    {
        var estimate = ComplexityEstimator.EstimateTime(Series(1 << 20, n => 1e-5 * n * Math.Log2(n), jitter: false));
        Assert.Equal(ComplexityClass.Linearithmic, estimate.Class);
    }

    [Fact]
    public void QuadraticTime_IsQuadratic()
    {
        var estimate = ComplexityEstimator.EstimateTime(Series(32768, n => 1e-6 * n * n));
        Assert.Equal(ComplexityClass.Quadratic, estimate.Class);
    }

    [Fact]
    public void QuadraticTime_WithCacheCliff_IsStillQuadratic()
    {
        // Kalibrasyondaki kabarcık sıralaması: dizi önbelleğe sığmayı bırakınca bir katlamada süre 9 kat artıyor.
        var points = new List<ComplexityPoint>
        {
            new(16, 3.4), new(32, 3.6), new(64, 3.5), new(128, 3.4), new(256, 3.7), new(512, 3.8), new(1024, 3.9),
            new(2048, 5.7), new(4096, 11.6), new(8192, 25.0), new(16384, 236.6), new(32768, 1322.3)
        };

        Assert.Equal(ComplexityClass.Quadratic, ComplexityEstimator.EstimateTime(points).Class);
    }

    [Fact]
    public void CubicTime_IsCubic()
    {
        var estimate = ComplexityEstimator.EstimateTime(Series(2048, n => 2e-7 * n * n * n));
        Assert.Equal(ComplexityClass.Cubic, estimate.Class);
    }

    [Fact]
    public void FlatButScatteredTime_IsUndetermined()
    {
        double[] values = [145, 7, 97, 55, 38, 90, 166, 49, 157, 115];
        var points = values.Select((v, i) => new ComplexityPoint(16 << i, v)).ToList();

        var estimate = ComplexityEstimator.EstimateTime(points);

        Assert.Equal(ComplexityStatus.Undetermined, estimate.Status);
        Assert.Null(estimate.Class);
    }

    [Fact]
    public void TimeThatDropsWhileNGrows_IsUndetermined()
    {
        var points = Series(1 << 20, n => 0.0002 * n, jitter: false);
        points[^2] = points[^2] with { Value = points[^4].Value * 0.5 };

        Assert.Equal(ComplexityStatus.Undetermined, ComplexityEstimator.EstimateTime(points).Status);
    }

    [Fact]
    public void TooFewPoints_IsUndetermined()
    {
        var estimate = ComplexityEstimator.EstimateTime(Series(64, n => n));
        Assert.Equal(ComplexityStatus.Undetermined, estimate.Status);
    }

    [Fact]
    public void GrowthVisibleOnlyInLastPoints_IsUndetermined()
    {
        // Program çok hızlı: büyüme yalnızca son iki noktada görünüyor.
        var estimate = ComplexityEstimator.EstimateTime(Series(1 << 20, n => n >= 1 << 19 ? 20 : 0, jitter: false));
        Assert.Equal(ComplexityStatus.Undetermined, estimate.Status);
    }

    [Fact]
    public void PageSizedMemoryJitter_IsConstant()
    {
        var points = Enumerable.Range(0, 15).Select(i => new ComplexityPoint(16 << i, i % 3 == 0 ? 4 : 0)).ToList();
        Assert.Equal(ComplexityClass.Constant, ComplexityEstimator.EstimateSpace(points).Class);
    }

    [Fact]
    public void ArrayMemory_IsLinear()
    {
        // n tamsayılık dizi: 4n bayt, sayfaya (4 KB) yuvarlanmış.
        var points = Enumerable.Range(0, 12)
            .Select(i => 16 << i)
            .Select(n => new ComplexityPoint(n, Math.Floor(4.0 * n / 1024 / 4) * 4))
            .ToList();

        Assert.Equal(ComplexityClass.Linear, ComplexityEstimator.EstimateSpace(points).Class);
    }

    [Fact]
    public void TheilSen_IgnoresSingleOutlier()
    {
        var points = new List<(double, double)> { (1, 1), (2, 2), (3, 3), (4, 40), (5, 5) };
        Assert.Equal(1, ComplexityEstimator.TheilSen(points)!.Value, 3);
    }
}

/// <summary>[F5] Girdi üretici: aynı tohum aynı girdiyi verir; biçim şablona uyar.</summary>
public sealed class InputGeneratorTests
{
    [Fact]
    public void SameSeed_GivesSameInput()
    {
        var format = InputFormat.Parse("""{"template":"NIntegers"}""");
        Assert.Equal(InputGenerator.Generate(format, 100, 7), InputGenerator.Generate(format, 100, 7));
        Assert.NotEqual(InputGenerator.Generate(format, 100, 7), InputGenerator.Generate(format, 100, 8));
    }

    [Fact]
    public void NIntegers_HasNValuesInRange()
    {
        var format = InputFormat.Parse("""{"template":"NIntegers","valueMin":-5,"valueMax":5}""");
        var lines = InputGenerator.Generate(format, 50, 1).Split('\n', StringSplitOptions.RemoveEmptyEntries);

        Assert.Equal("50", lines[0]);
        var values = lines[1].Split(' ').Select(long.Parse).ToList();
        Assert.Equal(50, values.Count);
        Assert.All(values, v => Assert.InRange(v, -5, 5));
    }

    [Fact]
    public void NSortedIntegers_IsSorted_AndHasTarget()
    {
        var format = InputFormat.Parse("""{"template":"NSortedIntegers"}""");
        var lines = InputGenerator.Generate(format, 64, 3).Split('\n', StringSplitOptions.RemoveEmptyEntries);

        var values = lines[1].Split(' ').Select(long.Parse).ToList();
        Assert.Equal(values.Order(), values);
        Assert.Equal(3, lines.Length);
    }

    [Fact]
    public void Matrix_HasNRowsOfN()
    {
        var format = InputFormat.Parse("""{"template":"NxNMatrix"}""");
        var lines = InputGenerator.Generate(format, 8, 3).Split('\n', StringSplitOptions.RemoveEmptyEntries);

        Assert.Equal(9, lines.Length);
        Assert.All(lines.Skip(1), l => Assert.Equal(8, l.Split(' ').Length));
    }

    [Fact]
    public void NString_HasLengthN()
    {
        var format = InputFormat.Parse("""{"template":"NString"}""");
        var lines = InputGenerator.Generate(format, 40, 3).Split('\n', StringSplitOptions.RemoveEmptyEntries);

        Assert.Equal(40, lines[1].Length);
        Assert.All(lines[1], c => Assert.InRange(c, 'a', 'z'));
    }

    [Theory]
    [InlineData("SingleN", 1000)]
    [InlineData("NIntegers", 1000)]
    [InlineData("NSortedIntegers", 1000)]
    [InlineData("NxNMatrix", 30)]
    [InlineData("NString", 1000)]
    public void EstimateBytes_IsAnUpperBound(string template, int n)
    {
        var format = InputFormat.Parse($$"""{"template":"{{template}}"}""");
        Assert.True(InputGenerator.Generate(format, n, 5).Length <= InputGenerator.EstimateBytes(format, n));
    }

    [Fact]
    public void UnknownTemplate_IsRejected()
    {
        Assert.Throws<FormatException>(() => InputFormat.Parse("""{"template":"Graph"}"""));
    }
}
