using System;
using Avalonia.Media;

namespace Todoly.Services;

public static class BrushFactory
{
    public static readonly Color LightBackground = Color.Parse("#F7F7F7");
    public static readonly Color DarkBackground = Color.Parse("#202020");
    public static readonly Color White = Color.Parse("#FFFFFF");
    public static readonly Color Black = Color.Parse("#000000");

    private static SolidColorBrush Frozen(Color color)
    {
        var brush = new SolidColorBrush(color);
        return brush;
    }

    public static Color Mix(Color from, Color to, double amount)
    {
        amount = Math.Clamp(amount, 0, 1);
        var a = (byte)Math.Round(from.A + (to.A - from.A) * amount);
        var r = (byte)Math.Round(from.R + (to.R - from.R) * amount);
        var g = (byte)Math.Round(from.G + (to.G - from.G) * amount);
        var b = (byte)Math.Round(from.B + (to.B - from.B) * amount);
        return Color.FromArgb(a, r, g, b);
    }

    public static double Luminance(Color c) =>
        (0.2126 * c.R + 0.7152 * c.G + 0.0722 * c.B) / 255.0;

    public static IBrush Solid(string hex) => Frozen(Color.Parse(hex));

    public static IBrush Solid(Color color) => Frozen(color);

    public static IBrush WithAlpha(Color color, byte alpha) => Frozen(Color.FromArgb(alpha, color.R, color.G, color.B));

    public static IBrush PageBackground(bool isDark) => Solid(isDark ? DarkBackground : LightBackground);

    public static IBrush PageAccent(string baseHex, bool isDark)
    {
        var color = Color.Parse(baseHex);
        if (isDark)
            return Frozen(Mix(color, White, 0.36));

        if (Luminance(color) > 0.52)
            return Frozen(Mix(color, Black, 0.28));

        return Frozen(color);
    }

    public static Color AccentColor(string baseHex, bool isDark)
    {
        var color = Color.Parse(baseHex);
        if (isDark)
            return Mix(color, White, 0.36);
        return Luminance(color) > 0.52 ? Mix(color, Black, 0.28) : color;
    }
}
