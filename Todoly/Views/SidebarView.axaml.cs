using System;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;

namespace Todoly.Views;

public partial class SidebarView : UserControl
{
    public SidebarView()
    {
        InitializeComponent();
    }

    /// <summary>Raised when the user presses Enter in the search box.</summary>
    public event EventHandler? SearchSubmitted;

    public void FocusSearch()
    {
        var box = this.FindControl<TextBox>("SearchBox");
        if (box is null)
            return;
        box.Focus();
        box.SelectAll();
    }

    private void SearchBox_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter)
            return;

        SearchSubmitted?.Invoke(this, EventArgs.Empty);
        e.Handled = true;
    }
}
