using System;
using Avalonia.Markup.Xaml;
using Todoly.Services;

namespace Todoly;

/// <summary>XAML markup extension for vector icons: Data="{app:Icon sun}".</summary>
public sealed class IconExtension : MarkupExtension
{
    public IconExtension()
    {
    }

    public IconExtension(string key)
    {
        Key = key;
    }

    public string Key { get; set; } = "home";

    public override object ProvideValue(IServiceProvider serviceProvider) => AppIcons.Get(Key);
}
