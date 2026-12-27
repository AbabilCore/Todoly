using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Todoly.Models;
using Todoly.ViewModels;

namespace Todoly.Views;

public partial class MainView : UserControl
{
    public MainView()
    {
        InitializeComponent();
    }

    private MainViewModel? Vm => DataContext as MainViewModel;

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled)
            return;

        var vm = Vm;
        if (vm is null)
            return;

        var ctrl = (e.KeyModifiers & KeyModifiers.Control) != 0 || (e.KeyModifiers & KeyModifiers.Meta) != 0;

        if (ctrl && e.Key == Key.F)
        {
            FocusSearch(vm);
            e.Handled = true;
            return;
        }

        if (ctrl && e.Key == Key.N)
        {
            FocusAddTask(vm);
            e.Handled = true;
            return;
        }

        if (e.Key == Key.Escape)
        {
            if (CloseTopmostDialog(vm))
            {
                e.Handled = true;
                return;
            }

            if (vm.HasSelectedTask)
            {
                vm.CloseTaskDetails();
                e.Handled = true;
                return;
            }

            if (vm.HasSearchQuery)
            {
                vm.SearchQuery = string.Empty;
                e.Handled = true;
                return;
            }
        }

        if (e.Key == Key.Delete && vm.HasSelectedTask && !AnyDialogOpen(vm) && !IsTextInputFocused())
        {
            vm.SelectedTask?.DeleteCommand.Execute(null);
            e.Handled = true;
        }
    }

    private void FocusSearch(MainViewModel vm)
    {
        if (!vm.IsSidebarVisible)
            vm.IsSidebarVisible = true;

        Dispatcher.UIThread.Post(() => Sidebar.FocusSearch(), DispatcherPriority.Input);
    }

    private void FocusAddTask(MainViewModel vm)
    {
        if (vm.IsSettingsView || vm.IsSearchActive || !vm.CanAddTask)
            vm.SelectSmart(SmartListKind.MyDay);

        Dispatcher.UIThread.Post(() => TaskPage.FocusAddTask(), DispatcherPriority.Input);
    }

    private bool IsTextInputFocused()
    {
        var focused = TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement();
        if (focused is TextBox)
            return true;

        var current = focused as Visual;
        while (current is not null)
        {
            if (current is TextBox)
                return true;
            current = current.GetVisualParent();
        }

        return false;
    }

    private static bool AnyDialogOpen(MainViewModel vm) =>
        vm.ListEditorDialog.IsOpen || vm.DateDialog.IsOpen || vm.RepeatDialog.IsOpen || vm.ConfirmDialog.IsOpen || vm.AboutDialog.IsOpen;

    private static bool CloseTopmostDialog(MainViewModel vm)
    {
        if (vm.AboutDialog.IsOpen)
        {
            vm.AboutDialog.Close();
            return true;
        }

        if (vm.ConfirmDialog.IsOpen)
        {
            vm.ConfirmDialog.Close();
            return true;
        }

        if (vm.DateDialog.IsOpen)
        {
            vm.DateDialog.Close();
            return true;
        }

        if (vm.RepeatDialog.IsOpen)
        {
            vm.RepeatDialog.Close();
            return true;
        }

        if (vm.ListEditorDialog.IsOpen)
        {
            vm.ListEditorDialog.Close();
            return true;
        }

        return false;
    }
}
