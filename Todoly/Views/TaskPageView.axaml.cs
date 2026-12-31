using Avalonia.Controls;

namespace Todoly.Views;

public partial class TaskPageView : UserControl
{
    public TaskPageView()
    {
        InitializeComponent();
    }

    public void FocusAddTask()
    {
        TaskList.FocusAddTask();
    }
}
