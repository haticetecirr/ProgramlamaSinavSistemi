using ScottPlot;
using ScottPlot.Avalonia;
using ProgLab.InstructorApp.ViewModels;

namespace ProgLab.InstructorApp.Views;

/// <summary>[F7] ViewModel'deki grafik verisini ScottPlot ile çizer; veri yoksa grafik gizlenir.</summary>
internal static class ReportCharts
{
    public static void Show(AvaPlot view, ViewModels.LineSeries? series)
    {
        view.IsVisible = series is not null;
        view.Plot.Clear();
        if (series is null) return;

        var scatter = view.Plot.Add.Scatter(series.X, series.Y);
        scatter.MarkerSize = 6;
        view.Plot.Title(series.Title);
        view.Plot.XLabel(series.XLabel);
        view.Plot.YLabel(series.YLabel);
        view.Plot.Axes.AutoScale();
        view.Refresh();
    }

    public static void Show(AvaPlot view, ViewModels.BarSeries? series)
    {
        view.IsVisible = series is not null;
        view.Plot.Clear();
        if (series is null) return;

        view.Plot.Add.Bars(series.Values);
        var ticks = series.Labels.Select((label, i) => new Tick(i, label)).ToArray();
        view.Plot.Axes.Bottom.TickGenerator = new ScottPlot.TickGenerators.NumericManual(ticks);
        view.Plot.Axes.Bottom.TickLabelStyle.Rotation = series.Labels.Length > 4 ? 45 : 0;
        view.Plot.Axes.Bottom.TickLabelStyle.Alignment = series.Labels.Length > 4 ? Alignment.MiddleLeft : Alignment.UpperCenter;
        view.Plot.Title(series.Title);
        view.Plot.YLabel(series.YLabel);
        // [F9] Sayım grafiklerinde eksen yalnızca tam sayı gösterir ("0,2 öğrenci" anlamsızdı).
        view.Plot.Axes.Left.TickGenerator = series.Counts
            ? new ScottPlot.TickGenerators.NumericAutomatic { IntegerTicksOnly = true }
            : new ScottPlot.TickGenerators.NumericAutomatic();
        view.Plot.Axes.Margins(bottom: 0);
        view.Plot.Axes.AutoScale();
        view.Refresh();
    }
}
