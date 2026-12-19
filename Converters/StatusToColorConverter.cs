using System.Globalization;
using Avalonia;
using Avalonia.Data.Converters;
using Avalonia.Media;

namespace AvaloniaApp.Converters;

public class StatusToColorConverter : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
        => FindBrush(ResourceKeys(value).Background, "#6B7280");

    internal static (string Background, string Foreground) ResourceKeys(object? value)
    {
        var status = (value?.ToString() ?? "").Split(" · ", 2)[0];
        return status.ToLowerInvariant() switch
        {
            "admitted" or "active" or "in stock" or "paid" or "completed" or "scheduled" or "valid"
                or "posted" or "reconciled" or "approved" => ("SuccessGreen", "SuccessForeground"),
            "outpatient" or "low stock" or "warning" or "partial" or "pending" or "pending remittance"
                => ("Pending", "PendingForeground"),
            "er" or "stat" or "out of stock" or "critical" or "inactive" or "delinquent" or "invalid" or "voided" or "rejected"
                => ("DestructiveRed", "DestructiveForeground"),
            _ => ("GrayBlue", "InformationForeground")
        };
    }

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => throw new NotImplementedException();

    private static IBrush FindBrush(string key, string fallback)
    {
        var application = Application.Current;
        return application?.TryGetResource(key, application.ActualThemeVariant, out var resource) == true && resource is IBrush brush
            ? brush
            : new SolidColorBrush(Color.Parse(fallback));
    }
}

public class StatusToForegroundConverter : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
        => FindBrush(StatusToColorConverter.ResourceKeys(value).Foreground);

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => throw new NotImplementedException();

    private static IBrush FindBrush(string key)
    {
        var application = Application.Current;
        return application?.TryGetResource(key, application.ActualThemeVariant, out var resource) == true && resource is IBrush brush
            ? brush
            : Brushes.White;
    }
}
