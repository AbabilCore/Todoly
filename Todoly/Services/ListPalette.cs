using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Todoly.Services;

public sealed record ListColorInfo(string Key, string Label, string Hex);

public static class ListPalette
{
    public static readonly IReadOnlyList<ListColorInfo> Colors = new List<ListColorInfo>
    {
        new("blue", "Blue", "#2564CF"),
        new("teal", "Teal", "#038387"),
        new("green", "Green", "#107C10"),
        new("purple", "Purple", "#5C2E91"),
        new("orange", "Orange", "#C4590A"),
        new("red", "Red", "#C4314B"),
        new("pink", "Pink", "#C2185B"),
        new("gold", "Gold", "#9A6A00"),
        new("indigo", "Indigo", "#4B53BC"),
        new("slate", "Slate", "#486991"),
        new("cyan", "Cyan", "#00B7C3"),
        new("navy", "Navy", "#003B5C"),
        new("sky", "Sky", "#4A9FE8"),
        new("mint", "Mint", "#2AA889"),
        new("lime", "Lime", "#7AAB22"),
        new("forest", "Forest", "#285943"),
        new("yellow", "Yellow", "#E0B323"),
        new("amber", "Amber", "#D98200"),
        new("coral", "Coral", "#E76F51"),
        new("rose", "Rose", "#D64A7B"),
        new("magenta", "Magenta", "#A8328D"),
        new("lavender", "Lavender", "#8A70C7"),
        new("violet", "Violet", "#7048A8"),
        new("brown", "Brown", "#8A5A36"),
        new("charcoal", "Charcoal", "#454545"),
        new("gray", "Gray", "#747474"),
        new("black", "Black", "#222222")
    };

    public static readonly IReadOnlyList<(string Key, string Label)> Icons = new List<(string, string)>
    {
        ("home", "Home"),
        ("briefcase", "Work"),
        ("book", "Study"),
        ("cart", "Shopping"),
        ("plane", "Travel"),
        ("heart", "Personal"),
        ("flag", "Goals"),
        ("food", "Food"),
        ("pencil", "Ideas"),
        ("gift", "Gifts")
    };

    public static string Hex(string? colorKey)
    {
        var color = Colors.FirstOrDefault(c => c.Key.Equals(colorKey, StringComparison.OrdinalIgnoreCase));
        if (color is not null)
            return color.Hex;
        return TryNormalizeColor(colorKey, out var hex) ? hex : Colors[0].Hex;
    }

    public static string Label(string? colorKey)
    {
        var color = Colors.FirstOrDefault(c => c.Key.Equals(colorKey, StringComparison.OrdinalIgnoreCase));
        return color?.Label ?? (TryNormalizeColor(colorKey, out _) ? "Custom" : Colors[0].Label);
    }

    public static bool TryNormalizeColor(string? value, out string hex)
    {
        hex = string.Empty;
        if (string.IsNullOrWhiteSpace(value))
            return false;

        var input = value.Trim();
        if (input.StartsWith("#", StringComparison.Ordinal))
            input = input[1..];

        if (input.Length is 3 or 6 && input.All(Uri.IsHexDigit))
        {
            if (input.Length == 3)
                input = string.Concat(input.Select(c => new string(c, 2)));
            hex = "#" + input.ToUpperInvariant();
            return true;
        }

        if (input.StartsWith("rgb(", StringComparison.OrdinalIgnoreCase) && input.EndsWith(')'))
            input = input[4..^1];

        var channels = input.Split(',', StringSplitOptions.TrimEntries);
        if (channels.Length != 3 || !channels.All(channel =>
                int.TryParse(channel, NumberStyles.Integer, CultureInfo.InvariantCulture, out var component) && component is >= 0 and <= 255))
            return false;

        var values = channels.Select(channel => int.Parse(channel, CultureInfo.InvariantCulture)).ToArray();
        hex = $"#{values[0]:X2}{values[1]:X2}{values[2]:X2}";
        return true;
    }

    public static Avalonia.Media.Color Parse(string hex)
    {
        return Avalonia.Media.Color.Parse(hex);
    }
}
