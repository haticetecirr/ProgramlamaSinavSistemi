using System.ComponentModel;
using Avalonia.Controls;
using ProgLab.InstructorApp.ViewModels;

namespace ProgLab.InstructorApp.Views;

public partial class ComplexityReportView : UserControl
{
    private ComplexityReportViewModel? _vm;

    public ComplexityReportView()
    {
        InitializeComponent();
        DataContextChanged += (_, _) =>
        {
            if (_vm is not null) _vm.PropertyChanged -= OnChanged;
            _vm = DataContext as ComplexityReportViewModel;
            if (_vm is not null) _vm.PropertyChanged += OnChanged;
            Redraw();
        };
    }

    private void OnChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(ComplexityReportViewModel.TimeChart) or nameof(ComplexityReportViewModel.MemoryChart)) Redraw();
    }

    private void Redraw()
    {
        ReportCharts.Show(TimePlot, _vm?.TimeChart);
        ReportCharts.Show(MemoryPlot, _vm?.MemoryChart);
    }
}
