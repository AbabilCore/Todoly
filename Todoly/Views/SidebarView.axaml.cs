using Avalonia.Controls;
using Avalonia.Threading;

namespace Todoly.Views;

public partial class SidebarView : UserControl
{
    public SidebarView()
    {
        InitializeComponent();
    }

    public void FocusSearch()
    {
        var box = this.FindControl<TextBox>("SearchBox");
        if (box is null)
            return;
        box.Focus();
        box.SelectAll();
    }
}
