using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Styling;
using Avalonia.Themes.Fluent;

namespace Todoly.Services;

public static class AccentService
{
    public static readonly Color LightFallback = Color.Parse("#2564CF");
    public static readonly Color DarkFallback = Color.Parse("#4DA6FF");

    private static bool _useSystemAccent = true;
    private static bool _subscribed;

    public static void Initialize(bool useSystemAccent)
    {
        _useSystemAccent = useSystemAccent;

        if (Application.Current?.PlatformSettings is IPlatformSettings platformSettings)
        {
            if (!_subscribed)
            {
                platformSettings.ColorValuesChanged += OnColorValuesChanged;
                _subscribed = true;
            }
        }

        Apply();
    }

    public static void SetUseSystemAccent(bool useSystemAccent)
    {
        _useSystemAccent = useSystemAccent;
        Apply();
    }

    public static Color GetAccentColor(bool isDark)
    {
        if (_useSystemAccent)
        {
            var systemAccent = TryGetSystemAccent();
            if (systemAccent.HasValue)
                return systemAccent.Value;
        }

        return isDark ? DarkFallback : LightFallback;
    }

    private static void OnColorValuesChanged(object? sender, PlatformColorValues values)
    {
        if (_useSystemAccent)
            Apply(values.AccentColor1);
    }

    private static void Apply()
    {
        var systemAccent = _useSystemAccent ? TryGetSystemAccent() : null;
        Apply(systemAccent);
    }

    private static void Apply(Color? systemAccent)
    {
        var lightAccent = systemAccent ?? LightFallback;
        var darkAccent = systemAccent ?? DarkFallback;

        if (Application.Current is not { } app)
            return;

        UpdateThemeDictionary(app.Resources, ThemeVariant.Light, lightAccent, false);
        UpdateThemeDictionary(app.Resources, ThemeVariant.Dark, darkAccent, true);

        if (app.Resources is ResourceDictionary rootResources)
        {
            rootResources["AccentBrush"] = new SolidColorBrush(lightAccent);
            rootResources["AccentTextBrush"] = new SolidColorBrush(AccentText(lightAccent, false));
        }

        foreach (var style in app.Styles)
        {
            if (style is FluentTheme fluentTheme)
            {
                if (fluentTheme.Palettes.TryGetValue(ThemeVariant.Light, out var lightPalette))
                    lightPalette.Accent = lightAccent;
                if (fluentTheme.Palettes.TryGetValue(ThemeVariant.Dark, out var darkPalette))
                    darkPalette.Accent = darkAccent;
            }
        }
    }

    private static void UpdateThemeDictionary(IResourceDictionary resources, ThemeVariant variant, Color accent, bool isDark)
    {
        if (!resources.ThemeDictionaries.TryGetValue(variant, out var provider))
            return;

        if (provider is not ResourceDictionary dictionary)
            return;

        dictionary["AccentBrush"] = new SolidColorBrush(accent);
        dictionary["AccentHoverBrush"] = new SolidColorBrush(isDark
            ? Mix(accent, Colors.White, 0.14)
            : Mix(accent, Colors.Black, 0.10));
        dictionary["AccentPressedBrush"] = new SolidColorBrush(isDark
            ? Mix(accent, Colors.Black, 0.18)
            : Mix(accent, Colors.Black, 0.22));
        dictionary["AccentSoftBrush"] = new SolidColorBrush(isDark
            ? Mix(accent, Colors.Black, 0.72)
            : Mix(accent, Colors.White, 0.88));
        dictionary["AccentTextBrush"] = new SolidColorBrush(AccentText(accent, isDark));
        dictionary["OnAccentBrush"] = new SolidColorBrush(OnAccent(accent));

        if (isDark)
            dictionary["ToastActionBrush"] = new SolidColorBrush(AccentText(accent, true));
    }

    private static Color? TryGetSystemAccent()
    {
        try
        {
            if (Application.Current?.PlatformSettings is IPlatformSettings platformSettings)
            {
                var accent = platformSettings.GetColorValues().AccentColor1;
                if (accent.A > 0)
                    return accent;
            }
        }
        catch
        {
        }

        return null;
    }

    private static Color AccentText(Color accent, bool isDark)
    {
        if (isDark)
            return Mix(accent, Colors.White, 0.42);

        return Luminance(accent) > 0.52
            ? Mix(accent, Colors.Black, 0.28)
            : accent;
    }

    private static Color OnAccent(Color accent)
    {
        return Luminance(accent) > 0.58 ? Colors.Black : Colors.White;
    }

    private static double Luminance(Color color) =>
        (0.2126 * color.R + 0.7152 * color.G + 0.0722 * color.B) / 255.0;

    private static Color Mix(Color from, Color to, double amount)
    {
        amount = Math.Clamp(amount, 0, 1);
        return Color.FromArgb(
            (byte)Math.Round(from.A + (to.A - from.A) * amount),
            (byte)Math.Round(from.R + (to.R - from.R) * amount),
            (byte)Math.Round(from.G + (to.G - from.G) * amount),
            (byte)Math.Round(from.B + (to.B - from.B) * amount));
    }
}
