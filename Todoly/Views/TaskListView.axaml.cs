using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Todoly.ViewModels;

namespace Todoly.Views;

public partial class TaskListView : UserControl
{
    public TaskListView()
    {
        InitializeComponent();
    }

    private MainViewModel? Vm => DataContext as MainViewModel;

    public void FocusAddTask()
    {
        if (!AddTaskBox.IsVisible)
            return;
        AddTaskBox.Focus();
        AddTaskBox.SelectAll();
    }

    private void AddTaskBox_KeyDown(object? sender, KeyEventArgs e)
    {
        if (Vm is null)
            return;

        if (e.Key == Key.Enter)
        {
            Vm.AddTaskFromInput();
            e.Handled = true;
        }
        else if (e.Key == Key.Escape)
        {
            Vm.NewTaskTitle = string.Empty;
            e.Handled = true;
        }
    }

    private void TaskRow_Tapped(object? sender, TappedEventArgs e)
    {
        if (sender is not Control row || row.DataContext is not TaskItemViewModel item || Vm is null)
            return;

        if (IsFromButton(e.Source, row))
            return;

        Vm.OpenTask(item);
    }

    private void TaskRow_PointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (sender is not Control row || row.DataContext is not TaskItemViewModel item || Vm is null)
            return;

        var point = e.GetCurrentPoint(row);
        if (!point.Properties.IsRightButtonPressed)
            return;

        e.Handled = true;
        ShowTaskContextMenu(row, item);
    }

    private void ShowTaskContextMenu(Control target, TaskItemViewModel item)
    {
        var vm = Vm;
        if (vm is null)
            return;

        var flyout = new MenuFlyout();
        flyout.FlyoutPresenterClasses.Add("modernMenuPresenter");

        var myDay = new MenuItem { Header = item.IsMyDay ? "Remove from My Day" : "Add to My Day" };
        myDay.Click += (_, _) => item.ToggleMyDayCommand.Execute(null);
        flyout.Items.Add(myDay);

        var important = new MenuItem { Header = item.IsImportant ? "Remove importance" : "Mark as important" };
        important.Click += (_, _) => item.ToggleImportantCommand.Execute(null);
        flyout.Items.Add(important);

        var complete = new MenuItem { Header = item.IsCompleted ? "Mark as active" : "Complete task" };
        complete.Click += (_, _) => item.ToggleCompletedCommand.Execute(null);
        flyout.Items.Add(complete);

        flyout.Items.Add(new Separator());

        var moveHeader = new MenuItem { Header = "Move to list", IsEnabled = false };
        flyout.Items.Add(moveHeader);
        foreach (var list in vm.AllLists.Where(l => !ReferenceEquals(l, item.OwnerList)))
        {
            var move = new MenuItem { Header = list.Name };
            move.Click += (_, _) => vm.MoveTaskToList(item, list);
            flyout.Items.Add(move);
        }

        flyout.Items.Add(new Separator());

        var delete = new MenuItem { Header = "Delete task" };
        delete.Click += (_, _) => item.DeleteCommand.Execute(null);
        flyout.Items.Add(delete);

        flyout.ShowAt(target);
    }

    private static bool IsFromButton(object? source, Control stopAt)
    {
        var current = source as Visual;
        while (current is not null && !ReferenceEquals(current, stopAt))
        {
            if (current is Button)
                return true;
            current = current.GetVisualParent();
        }
        return false;
    }
}
