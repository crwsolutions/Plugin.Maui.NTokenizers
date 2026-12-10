using System.Globalization;

namespace Plugin.Maui.NTokenizers.AiChat.App;

/// <summary>Inverts a boolean: <see langword="true"/> becomes <see langword="false"/> and back.</summary>
public sealed class InvertedBooleanConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is not bool b || !b;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}