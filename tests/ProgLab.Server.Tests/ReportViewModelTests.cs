using ProgLab.InstructorApp.ViewModels;
using ProgLab.Shared.Dtos;
using ProgLab.Shared.Enums;

namespace ProgLab.Server.Tests;

/// <summary>[F7] Rapor ekranlarının metinleri ve grafik verisi (grafik çizimi ScottPlot'a bırakılır).</summary>
public sealed class ReportViewModelTests
{
    [Fact]
    public void ScoreHistogram_PutsMaxIntoLastBin()
    {
        var chart = ReportTexts.ScoreHistogram([0m, 1.9m, 2m, 6.5m, 10m, 10m], 10m);

        Assert.Equal(["0–2", "2–4", "4–6", "6–8", "8–10"], chart.Labels);
        Assert.Equal([2d, 1d, 0d, 1d, 2d], chart.Values);
        Assert.True(chart.Counts); // [F9] eksen tam sayı
    }

    [Fact]
    public void Charts_UseFastestTimeAndMedianMemory_AndSkipTimeouts()
    {
        ComplexityMeasurementDto M(int n, decimal? ms, int? kb, bool timedOut = false) => new(n, 1, ms, kb, timedOut);
        var (time, memory) = ComplexityReportViewModel.Charts(
        [
            M(32, 5m, 10), M(32, 3m, 30), M(32, 4m, 20),
            M(16, 2m, 8),
            M(64, null, null, timedOut: true)
        ]);

        Assert.Equal([16d, 32d], time!.X);
        Assert.Equal([2d, 3d], time.Y);
        Assert.Equal([8d, 20d], memory!.Y);
        Assert.Equal((null, null), ComplexityReportViewModel.Charts([]));
    }

    [Fact]
    public void Texts_DescribeCompileComplexityAndScoreParts()
    {
        var row = new CodingReportRowDto(1, 2, "S001", "Ali Veli", 3, 1, 9, RunStatus.Done, true, false, 0, 1, null, 2m, 4m,
            [new ReportTestDto(1, false, 1m, TestStatus.Ok, 1.5m, 900), new ReportTestDto(2, true, 2m, TestStatus.WrongAnswer, 1m, 900)],
            ComplexityStatus.Estimated, ComplexityClass.Constant, 0.98m, true, ComplexityStatus.Undetermined, null, null, null,
            3.5m, 1.5m, 0m, 5m, true, 2, null);

        var display = new CodingReportRow(row);
        Assert.Equal("Derlendi (1 uyarı)", display.CompileText);
        Assert.Equal("2/4", display.TestText);
        // [F9] Liste hücresi kısa (R² yalnızca ipucunda ve ayrıntıda): uzun metin yanındaki sütuna taşıyordu.
        Assert.Equal("O(1) ✓", display.TimeText);
        Assert.Equal("O(1) (R² 0.98) ✓", display.TimeDetail.Replace(',', '.'));
        Assert.Contains("Zaman karmaşıklığı: O(1) (R² 0.98) ✓", ComplexityReportViewModel.Describe(row, null).Replace(',', '.'));
        Assert.Equal("Belirlenemedi · karar bekliyor", display.SpaceText);
        Assert.Equal("5 (geçici)", display.ScoreText);

        var detail = ComplexityReportViewModel.Describe(row, null);
        Assert.Contains("Test 2 (gizli)", detail);
        Assert.Contains("Puan: test 3.5 + zaman 1.5 + bellek 0 = 5 (geçici)", detail.Replace(',', '.'));
        Assert.Contains("Deneme sayısı: 2 · başarılı derleme yok", detail);

        Assert.Equal("Derlenemedi (2 hata)", ReportTexts.Compile(row with { CompiledOk = false, ErrorCount = 2 }));
        Assert.Equal("Kod yok", ReportTexts.Compile(row with { OfficialRunId = null }));
        Assert.Equal("%66.7", ReportTexts.Percent(0.6667m).Replace(',', '.'));
    }

    [Fact]
    public void ClassReport_BuildsSummaryAndCharts()
    {
        var vm = new ClassReportViewModel(null!, 1, () => { });
        vm.Apply(new ClassReportDto(1, "Final", "A şubesi", 10m, 30, 2, 8.25m, 8.25m, 10m, 6.5m, 0.75m, 1m, 0.5m, 0, 1,
            [new ClassQuestionStatDto(5, 1, QuestionType.Coding, "Kare", 10m, 0.5m, 1.2m, 900)],
            [new ClassStudentStatDto(1, "S001", "Ali", 11, SubmissionStatus.Submitted, 10m, 1, 1m, 1.2m, 900, 1m, 1m, false),
             new ClassStudentStatDto(2, "S002", "Ayşe", 12, SubmissionStatus.Submitted, 6.5m, 0, 0.5m, 1.1m, 800, 1m, 0m, true)],
            [new ComplexityDistributionDto(5, 1, true, ComplexityClass.Constant, 2), new ComplexityDistributionDto(5, 1, false, null, 1)]));

        Assert.Contains("2/30 öğrenci teslim etti", vm.SummaryText);
        Assert.Contains("Ortalama 8.25 · medyan 8.25", vm.SummaryText.Replace(',', '.'));
        Assert.Contains("Belirlenemedi: zaman 0, bellek 1", vm.ComplexityText);
        Assert.Equal("6.5 (geçici)", vm.Students[1].ScoreText.Replace(',', '.'));
        Assert.Equal([50d], vm.QuestionChart!.Values);
        Assert.False(vm.QuestionChart.Counts); // yüzde: kesirli değer olabilir
        Assert.True(vm.DistributionChart!.Counts);
        Assert.Equal(["S1 zaman O(1)", "S1 bellek ?"], vm.DistributionChart!.Labels);
        Assert.Equal(2, vm.ScoreChart!.Values.Sum());
    }
}
