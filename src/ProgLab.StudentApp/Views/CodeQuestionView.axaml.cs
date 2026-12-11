using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Styling;
using AvaloniaEdit.Rendering;
using ProgLab.StudentApp.ViewModels;

namespace ProgLab.StudentApp.Views;

/// <summary>
/// [FİNAL] Kod sorusu ekranı. AvaloniaEdit'in metni bağlanabilir olmadığı için kod ile ViewModel burada eşitlenir;
/// derleme hatası olan satırlar kırmızı, uyarılı satırlar sarı zeminle işaretlenir.
/// </summary>
public sealed partial class CodeQuestionView : UserControl
{
    private readonly LineMarkerRenderer _markers = new();
    private CodeQuestionViewModel? _vm;
    private bool _syncing;

    public CodeQuestionView()
    {
        InitializeComponent();
        ApplyHighlighting();
        ActualThemeVariantChanged += (_, _) => ApplyHighlighting();
        Editor.Options.ConvertTabsToSpaces = true;
        Editor.Options.IndentationSize = 4;
        Editor.TextArea.TextView.BackgroundRenderers.Add(_markers);
        Editor.TextChanged += OnEditorTextChanged;
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_vm is not null)
        {
            _vm.PropertyChanged -= OnViewModelChanged;
        }

        _vm = DataContext as CodeQuestionViewModel;
        if (_vm is null)
        {
            return;
        }

        _vm.PropertyChanged += OnViewModelChanged;
        SetEditorText(_vm.CodeText);
        Editor.IsReadOnly = _vm.IsReadOnly;
        ApplyMarkers();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        if (_vm is not null)
        {
            _vm.PropertyChanged -= OnViewModelChanged;
            _vm = null;
        }
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        if (_vm is null && DataContext is CodeQuestionViewModel vm)
        {
            _vm = vm;
            _vm.PropertyChanged += OnViewModelChanged;
            SetEditorText(vm.CodeText);
            Editor.IsReadOnly = vm.IsReadOnly;
            ApplyMarkers();
        }
    }

    /// <summary>[F9] Renkler temaya göre seçilir (koyu temada hazır C++ renkleri okunmuyordu).</summary>
    private void ApplyHighlighting() =>
        Editor.SyntaxHighlighting = EditorHighlighting.For(ActualThemeVariant == ThemeVariant.Dark);

    private void OnEditorTextChanged(object? sender, EventArgs e)
    {
        if (!_syncing && _vm is not null)
        {
            _vm.CodeText = Editor.Text;
        }
    }

    private void OnViewModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(CodeQuestionViewModel.CodeText) when _vm!.CodeText != Editor.Text:
                SetEditorText(_vm.CodeText);
                break;
            case nameof(CodeQuestionViewModel.IsReadOnly):
                Editor.IsReadOnly = _vm!.IsReadOnly;
                break;
            case nameof(CodeQuestionViewModel.Markers):
                ApplyMarkers();
                break;
        }
    }

    private void SetEditorText(string text)
    {
        _syncing = true;
        try
        {
            Editor.Text = text;
        }
        finally
        {
            _syncing = false;
        }
    }

    private void ApplyMarkers()
    {
        _markers.Markers = _vm?.Markers ?? [];
        Editor.TextArea.TextView.InvalidateLayer(KnownLayer.Background);
    }

    /// <summary>Hatalı satırın zeminini boyar.</summary>
    private sealed class LineMarkerRenderer : IBackgroundRenderer
    {
        private static readonly IBrush ErrorBrush = new SolidColorBrush(Color.FromArgb(70, 239, 83, 80));
        private static readonly IBrush WarningBrush = new SolidColorBrush(Color.FromArgb(60, 255, 193, 7));

        public IReadOnlyList<LineMarker> Markers { get; set; } = [];

        public KnownLayer Layer => KnownLayer.Background;

        public void Draw(TextView textView, DrawingContext drawingContext)
        {
            if (Markers.Count == 0 || textView.Document is null)
            {
                return;
            }

            foreach (var line in textView.VisualLines)
            {
                var number = line.FirstDocumentLine.LineNumber;
                var marks = Markers.Where(m => m.Line == number).ToList();
                if (marks.Count == 0)
                {
                    continue;
                }

                var brush = marks.Any(m => m.IsError) ? ErrorBrush : WarningBrush;
                var top = line.VisualTop - textView.VerticalOffset;
                drawingContext.FillRectangle(brush, new Rect(0, top, Math.Max(textView.Bounds.Width, 1), line.Height));
            }
        }
    }
}
