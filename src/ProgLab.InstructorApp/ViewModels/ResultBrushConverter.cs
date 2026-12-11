using System.Globalization;
using Avalonia.Data.Converters;
using Avalonia.Media;

namespace ProgLab.InstructorApp.ViewModels;

/// <summary>Başarılı sonucu yeşil, başarısızı kırmızı gösterir (doğrulama ve test sonuçları).</summary>
public sealed class ResultBrushConverter : IValueConverter
{
    public static readonly ResultBrushConverter Instance = new();

    private static readonly IBrush Ok = new SolidColorBrush(Color.Parse("#2E7D32"));
    private static readonly IBrush Fail = new SolidColorBrush(Color.Parse("#C62828"));

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => value is true ? Ok : Fail;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}
