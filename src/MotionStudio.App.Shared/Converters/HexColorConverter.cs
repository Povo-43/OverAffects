using System;
using System.Globalization;
using Avalonia.Data.Converters;
using Avalonia.Media;

namespace MotionStudio.App.Converters;

/// <summary>"#RRGGBB" / "#AARRGGBB" 文字列と Avalonia の <see cref="Color"/> を相互変換する。</summary>
public sealed class HexColorConverter : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is string hex && Color.TryParse(hex.Trim(), out var color)) return color;
        return Colors.White;
    }

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is Color color)
        {
            return color.A == 0xFF
                ? $"#{color.R:X2}{color.G:X2}{color.B:X2}"
                : $"#{color.A:X2}{color.R:X2}{color.G:X2}{color.B:X2}";
        }
        return "#FFFFFF";
    }
}
