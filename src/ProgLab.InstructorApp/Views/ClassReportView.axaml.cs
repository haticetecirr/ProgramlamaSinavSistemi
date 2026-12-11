using System.ComponentModel;
using Avalonia.Controls;
using ProgLab.InstructorApp.ViewModels;

namespace ProgLab.InstructorApp.Views;

public partial class ClassReportView : UserControl
{
    private ClassReportViewModel? _vm;

    public ClassReportView()
    {
        InitializeComponent();
        DataContextChanged += (_, _) =>
        {
            if (_vm is not null) _vm.PropertyChanged -= OnChanged;
            _vm = DataContext as ClassReportViewModel;
            if (_vm is not null) _vm.PropertyChanged += OnChanged;
            Redraw();
        };
    }

    private void OnChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(ClassReportViewModel.ScoreChart) or nameof(ClassReportViewModel.QuestionChart)
            or nameof(ClassReportViewModel.DistributionChart)) Redraw();
    }

    private void Redraw()
    {
        ReportCharts.Show(ScorePlot, _vm?.ScoreChart);
        ReportCharts.Show(QuestionPlot, _vm?.QuestionChart);
        ReportCharts.Show(DistributionPlot, _vm?.DistributionChart);
    }
}
