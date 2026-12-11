using ProgLab.Shared.Enums;

namespace ProgLab.Runner.Complexity;

/// <summary>[F5] Bir ölçüm noktası: girdi boyutu ve medyan değer (ms veya KB).</summary>
public sealed record ComplexityPoint(int N, double Value);

/// <summary>[F5] Bir aday modelin uyumu (rapor ve kalibrasyon için).</summary>
public sealed record ModelFit(ComplexityClass Class, double A, double B, double R2);

/// <summary>[F5] Tahmin. Belirlenemediyse <see cref="Class"/> boştur ve <see cref="Reason"/> nedenini söyler.</summary>
public sealed record ComplexityEstimate(ComplexityStatus Status, ComplexityClass? Class, double? R2, string Reason, IReadOnlyList<ModelFit> Fits)
{
    public static ComplexityEstimate Undetermined(string reason, IReadOnlyList<ModelFit>? fits = null) =>
        new(ComplexityStatus.Undetermined, null, null, reason, fits ?? []);
}

/// <summary>
/// [F5] Tasarım 16.5: ölçüm noktalarına O(log n), O(n), O(n log n), O(n²), O(n³), O(2ⁿ) modellerini
/// y ≈ a·f(n) + b biçiminde uydurur ve en iyi uyanı seçer. Kesin Big-O değil, ölçüme dayalı tahmindir.
/// <para>
/// Kalibrasyon (F5, gerçek C programlarıyla) sonucunda tasarımdaki yöntem şöyle somutlaştırıldı:
/// <list type="bullet">
/// <item>Model yalnızca "büyüme bölgesine" (süre tabanın 2 katını aştıktan sonrası) uydurulur.</item>
/// <item>Büyüme derecesi en büyük n'lerdeki log-log eğiminden (Theil–Sen) okunur; O(n²) ve O(n³) bu eğimle ayrılır.
/// Gerekçe: önbellek eşikleri küçük n'lerde eğriyi bozar, asimptotik davranış en büyük n'lerde görünür.</item>
/// <item>O(n) ile O(n log n) birim maliyetin eğilimiyle ayrılır (bkz. <see cref="LinearithmicTrend"/>).</item>
/// <item>R² ≥ 0,90 koşulu O(n log n) ve altı için aranır.</item>
/// </list>
/// </para>
/// </summary>
public static class ComplexityEstimator
{
    public const int MinPoints = 5;

    /// <summary>En iyi modelin R²'si bunun altındaysa "Belirlenemedi" (tasarım: 0.90).</summary>
    public const double MinR2 = 0.90;

    /// <summary>
    /// Sadelik kuralı: daha basit model en iyiye bu kadar yakınsa basit olan seçilir. Tasarımda 0.02'ydi; kalibrasyonda
    /// önbellek etkisiyle O(n²) programların O(n³)'e yakın uyduğu görüldü. Gereğinden kötü sınıf öğrenciyi cezalandırır,
    /// gereğinden iyi sınıf cezalandırmaz; belirsizlikte daha basit sınıf seçilsin diye 0.05 alındı.
    /// </summary>
    public const double SimplicityMargin = 0.05;

    /// <summary>
    /// Büyüme bölgesinde en az bu kadar nokta olmalı (eğim için en az 3 nokta gerekir). Tasarımdaki "en az 5 n" kuralı
    /// tüm ölçüme uygulanır (<see cref="MinPoints"/>). n her adımda ikiye katlandığı için O(n³) bir programın süresi adım
    /// başına 8 kat artar: başlatma süresinin 2 katından bütçe sınırına kadar ancak 3 adım sığar.
    /// </summary>
    public const int MinGrowthPoints = 3;

    /// <summary>Süre tabanın bu katını aştıktan sonraki noktalar büyüme bölgesidir (süreç başlatma süresi ölçümde ≈1,5 kata kadar dalgalanıyor).</summary>
    public const double GrowthStartRatio = 2.0;

    /// <summary>Süre: değişim 1 ms'den azsa veya en büyük/en küçük oranı 1,5'ten küçükse O(1).</summary>
    public const double ConstantTimeRangeMs = 1.0, ConstantTimeRatio = 1.5;

    /// <summary>
    /// Bellek: değişim bundan azsa O(1). Tasarımdaki ilk tahmin 64 KB'tı; kalibrasyonda sabit bellekli programların
    /// dalgalanması en fazla bir sayfa (4 KB) çıktı, 16 bin elemanlı int dizisi (64 KB) ise O(1) sayılıyordu. 24 KB seçildi.
    /// </summary>
    public const double ConstantSpaceRangeKb = 24;

    private static readonly (ComplexityClass Class, Func<double, double> F)[] Models =
    [
        (ComplexityClass.Logarithmic, n => Math.Log2(n)),
        (ComplexityClass.Linear, n => n),
        (ComplexityClass.Linearithmic, n => n * Math.Log2(n)),
        (ComplexityClass.Quadratic, n => n * n),
        (ComplexityClass.Cubic, n => n * n * n),
        (ComplexityClass.Exponential, n => Math.Pow(2, n))
    ];

    /// <summary>Derece ve birim maliyet eğilimi en büyük bu kadar büyüme noktasından hesaplanır.</summary>
    public const int TopPoints = 5;

    /// <summary>Bir nokta, kendinden önceki en büyük değerin bu oranının altına düşerse ölçüm gürültülü sayılır.</summary>
    public const double DropTolerance = 0.7;

    /// <summary>
    /// Birim maliyet her katlamada bundan fazla artıyorsa O(n log n). Kuramsal artış 1/log₂n ≈ %5,5 (n = 2¹⁶…2²⁰),
    /// O(n)'de 0. Kalibrasyonda tek ölçümün gürültüsü katlama başına ±%5 kadar çıktı (dizüstü bilgisayar, işlemci
    /// frekansı değişiyor); eşik, O(n) çözümün yanlışlıkla O(n log n) sayılmasını (öğrenciyi cezalandıran hata) azaltmak
    /// için ortanın biraz üstünde, %4 seçildi. Bu ayrım tahminin en az güvenilir kısmıdır; öğretmen kararı değiştirebilir (F6).
    /// </summary>
    public const double LinearithmicTrend = 0.04;

    /// <summary>Ölçümler hiçbir eğilim göstermiyor ama birbirinden çok farklıysa (değişim katsayısı) gürültülüdür.</summary>
    public const double NoisyVariation = 0.35;

    public static ComplexityEstimate EstimateTime(IReadOnlyList<ComplexityPoint> points) => Estimate(points, isTime: true);

    /// <summary>Bellek noktaları taban bellek çıkarılmış olmalıdır.</summary>
    public static ComplexityEstimate EstimateSpace(IReadOnlyList<ComplexityPoint> points) => Estimate(points, isTime: false);

    /// <summary>
    /// [F7] Ölçümün tamamı için tahmin. "Sabit" kararı yalnızca ölçüm n üst sınırına veya girdi boyutu sınırına kadar
    /// sürdüyse verilir: süre bütçesi küçük n'lerde biterse O(n) bir program da düz görünür ve yanlışlıkla
    /// "O(1), uyumlu" sayılırdı (öğrenciye hak etmediği puan). Bu durumda sonuç "Belirlenemedi" olur ve eğitmene kalır.
    /// </summary>
    public static (ComplexityEstimate Time, ComplexityEstimate Space) Estimate(BenchmarkResult result) =>
        (RequireFullRange(EstimateTime(result.TimePoints), result), RequireFullRange(EstimateSpace(result.MemoryPoints), result));

    internal static ComplexityEstimate RequireFullRange(ComplexityEstimate estimate, BenchmarkResult result) =>
        estimate is { Status: ComplexityStatus.Estimated, Class: ComplexityClass.Constant } && !result.ReachedSizeLimit
            ? ComplexityEstimate.Undetermined(
                $"Ölçüm büyük n değerlerine ulaşamadan durdu ({result.StopReason}); sabit karmaşıklık güvenle söylenemez.", estimate.Fits)
            : estimate;

    private static ComplexityEstimate Estimate(IReadOnlyList<ComplexityPoint> points, bool isTime)
    {
        if (points.Count < MinPoints)
        {
            return ComplexityEstimate.Undetermined($"Yeterli ölçüm noktası yok ({points.Count} < {MinPoints}).");
        }

        var ys = points.Select(p => p.Value).ToArray();
        bool isConstant;
        if (isTime)
        {
            // Eğilim, tek tek uç değerlere değil ilk ve son üçte birin medyanlarına bakılarak ölçülür (süreç başlatma gürültüsü).
            var third = Math.Max(1, ys.Length / 3);
            var low = BenchmarkResult.Median(ys.Take(third));
            var high = BenchmarkResult.Median(ys.Skip(ys.Length - third));
            isConstant = high - low < ConstantTimeRangeMs || high < ConstantTimeRatio * Math.Max(low, 1e-9);
            if (isConstant && CoefficientOfVariation(ys) > NoisyVariation)
            {
                return ComplexityEstimate.Undetermined("Ölçümler çok gürültülü: süre n'e bağlı bir eğilim göstermeden dalgalanıyor.");
            }
        }
        else
        {
            isConstant = ys.Max() - ys.Min() < ConstantSpaceRangeKb;
        }

        if (isConstant)
        {
            return new ComplexityEstimate(ComplexityStatus.Estimated, ComplexityClass.Constant, null,
                isTime ? "Süre n ile anlamlı biçimde değişmedi." : "Bellek n ile anlamlı biçimde değişmedi.", []);
        }

        // Model yalnızca büyümenin görüldüğü noktalara uydurulur: küçük n'lerde süre, süreç başlatma maliyetinden ibarettir
        // ve şekil hakkında bilgi taşımaz, yalnızca gürültü taşır. Bellekte bir sayfanın (4 KB) altı gürültüdür.
        var growth = GrowthRegion(points, isTime);
        if (growth.Count < MinGrowthPoints)
        {
            return ComplexityEstimate.Undetermined(
                $"Program çok hızlı: büyümenin ölçülebildiği nokta sayısı yetersiz ({growth.Count} < {MinGrowthPoints}).");
        }

        // n büyürken ölçüm belirgin biçimde düşüyorsa ölçüm güvenilir değildir.
        var runningMax = 0.0;
        foreach (var p in growth)
        {
            if (p.Value < DropTolerance * runningMax)
            {
                return ComplexityEstimate.Undetermined("Ölçümler çok gürültülü: n büyürken değer belirgin biçimde düştü.");
            }

            runningMax = Math.Max(runningMax, p.Value);
        }

        var weighted = isTime;
        var fits = Models
            .Select(m => Fit(growth, m.Class, m.F, weighted))
            .Where(f => f is not null)
            .Select(f => f!)
            .ToList();

        // 1) Büyüme derecesi: en büyük n'lerdeki log-log eğimi. Taban (süreç başlatma) çıkarılır; tek bir sapan
        //    ölçüm sonucu değiştirmesin diye eğim, nokta çiftlerinin eğimlerinin medyanıdır (Theil–Sen).
        var baseline = isTime ? Baseline(points) : 0;
        var top = growth.TakeLast(TopPoints).ToList();
        var degree = TheilSen(top
            .Where(p => p.Value - baseline > 0)
            .Select(p => (Math.Log2(p.N), Math.Log2(p.Value - baseline)))
            .ToList());
        if (degree is not { } d)
        {
            return ComplexityEstimate.Undetermined("Büyüme eğimi hesaplanamadı.", fits);
        }

        ComplexityClass[] family = d switch
        {
            < 0.5 => [ComplexityClass.Logarithmic],
            < 1.6 => [ComplexityClass.Linear, ComplexityClass.Linearithmic],
            < 2.8 => [ComplexityClass.Quadratic],
            < 3.8 => [ComplexityClass.Cubic],
            _ => [ComplexityClass.Exponential]
        };

        var candidates = fits.Where(f => family.Contains(f.Class)).ToList();
        if (candidates.Count == 0)
        {
            return ComplexityEstimate.Undetermined($"Ölçülen büyüme eğimine ({d:0.00}) uyan model bulunamadı.", fits);
        }

        // 2) O(n) ile O(n log n) eğimle ayrılamaz (log n çarpanı 16 kat n aralığında yalnızca ~1,25 kat değişir).
        //    Süre için birim maliyet (süre − taban) / n'nin n ikiye katlandıkça artıp artmadığına bakılır:
        //    O(n)'de sabit kalır, O(n log n)'de her katlamada ~%5 artar. Bellek için R² ve sadelik kuralı kullanılır.
        ModelFit chosen;
        var note = $"eğim {d:0.00}";
        if (family.Length == 1)
        {
            chosen = candidates[0];
        }
        else if (isTime)
        {
            var trend = UnitCostTrend(top, baseline);
            note += $", birim maliyet artışı/katlama %{(trend ?? 0) * 100:0.0}";
            var cls = trend is > LinearithmicTrend ? ComplexityClass.Linearithmic : ComplexityClass.Linear;
            chosen = candidates.FirstOrDefault(f => f.Class == cls) ?? candidates[0];
        }
        else
        {
            var best = candidates.MaxBy(f => f.R2)!;
            chosen = candidates.Where(f => f.R2 >= best.R2 - SimplicityMargin).MinBy(f => f.Class)!;
        }

        // 3) Uyum kontrolü (tasarım: R² < 0,90 → Belirlenemedi). O(n²) ve üstünde önbellek eşikleri (dizinin önbelleğe
        //    sığmayı bırakması) eğriyi a·f(n)+b biçiminden saptırır; orada derece yalnızca eğimden okunur ve R² yalnızca raporlanır.
        if (d < 1.6 && chosen.R2 < MinR2)
        {
            return ComplexityEstimate.Undetermined($"Ölçümler modele yeterince uymadı (R² = {chosen.R2:0.000}).", fits);
        }

        return new ComplexityEstimate(ComplexityStatus.Estimated, chosen.Class, chosen.R2, $"Tahmin edildi ({note}).", fits);
    }

    /// <summary>
    /// En küçük kareler: y ≈ a·f(n) + b, a > 0. Süre için ağırlıklı (1/(y+1)²: her noktanın göreli hatası eşit sayılır,
    /// süre gürültüsü süreyle orantılıdır); bellek için ağırlıksız (bellek gürültüsü sabit: ± bir sayfa). R² aynı ağırlıklarla.
    /// </summary>
    internal static ModelFit? Fit(IReadOnlyList<ComplexityPoint> points, ComplexityClass cls, Func<double, double> f, bool weighted)
    {
        double sw = 0, sx = 0, sy = 0, sxx = 0, sxy = 0;
        var xs = new double[points.Count];
        var ws = new double[points.Count];
        for (var i = 0; i < points.Count; i++)
        {
            var x = f(points[i].N);
            if (double.IsInfinity(x) || double.IsNaN(x)) return null;
            var y = points[i].Value;
            var w = weighted ? 1.0 / Math.Pow(Math.Max(y, 0) + 1, 2) : 1.0;
            xs[i] = x;
            ws[i] = w;
            sw += w; sx += w * x; sy += w * y; sxx += w * x * x; sxy += w * x * y;
        }

        var denominator = sw * sxx - sx * sx;
        if (Math.Abs(denominator) < 1e-300) return null;
        var a = (sw * sxy - sx * sy) / denominator;
        var b = (sy - a * sx) / sw;
        if (a <= 0) return null;

        var mean = sy / sw;
        double ssRes = 0, ssTot = 0;
        for (var i = 0; i < points.Count; i++)
        {
            var y = points[i].Value;
            ssRes += ws[i] * Math.Pow(y - (a * xs[i] + b), 2);
            ssTot += ws[i] * Math.Pow(y - mean, 2);
        }

        return new ModelFit(cls, a, b, ssTot <= 0 ? 0 : 1 - ssRes / ssTot);
    }

    /// <summary>Bellek ölçümünün çözünürlüğü: işletim sistemi sayfası.</summary>
    public const double PageKb = 4;

    /// <summary>Süre: taban (ilk noktaların en küçüğü) 2 katını aştığı ilk noktadan sonrası. Bellek: bir sayfadan büyük noktalar.</summary>
    internal static List<ComplexityPoint> GrowthRegion(IReadOnlyList<ComplexityPoint> points, bool isTime)
    {
        if (!isTime)
        {
            return points.Where(p => p.Value >= PageKb).ToList();
        }

        var baseline = Baseline(points);
        var start = -1;
        for (var i = 0; i < points.Count; i++)
        {
            if (points[i].Value >= GrowthStartRatio * baseline && points[i].Value - baseline >= ConstantTimeRangeMs)
            {
                start = i;
                break;
            }
        }

        return start < 0 ? [] : points.Skip(start).ToList();
    }

    private static double CoefficientOfVariation(double[] values)
    {
        var mean = values.Average();
        if (mean <= 0) return 0;
        return Math.Sqrt(values.Sum(v => (v - mean) * (v - mean)) / values.Length) / mean;
    }

    /// <summary>Süre tabanı: ilk üçte birdeki en küçük değer (yalnızca süreç başlatma maliyeti).</summary>
    internal static double Baseline(IReadOnlyList<ComplexityPoint> points) =>
        points.Take(Math.Max(1, points.Count / 3)).Min(p => p.Value);

    /// <summary>Theil–Sen eğimi: tüm nokta çiftlerinin eğimlerinin medyanı. En az 3 nokta gerekir.</summary>
    internal static double? TheilSen(IReadOnlyList<(double X, double Y)> points)
    {
        if (points.Count < 3) return null;
        var slopes = new List<double>();
        for (var i = 0; i < points.Count; i++)
        for (var j = i + 1; j < points.Count; j++)
        {
            var dx = points[j].X - points[i].X;
            if (dx > 0) slopes.Add((points[j].Y - points[i].Y) / dx);
        }

        return slopes.Count == 0 ? null : BenchmarkResult.Median(slopes);
    }

    /// <summary>Birim maliyetin ((y − taban) / n) n her ikiye katlandığında göreli değişimi (Theil–Sen); hesaplanamazsa boş.</summary>
    internal static double? UnitCostTrend(IReadOnlyList<ComplexityPoint> points, double baseline)
    {
        var unit = points
            .Where(p => p.Value - baseline > 0)
            .Select(p => (X: Math.Log2(p.N), Y: (p.Value - baseline) / p.N))
            .ToList();
        var slope = TheilSen(unit);
        if (slope is not { } s) return null;
        var level = BenchmarkResult.Median(unit.Select(u => u.Y));
        return level > 0 ? s / level : null;
    }
}
