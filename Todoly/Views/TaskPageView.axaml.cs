using System;
using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Threading;
using Todoly.ViewModels;

namespace Todoly.Views;

public partial class TaskPageView : UserControl
{
    private readonly DispatcherTimer _pageTransitionTimer = new()
    {
        Interval = TimeSpan.FromMilliseconds(90)
    };
    private MainViewModel? _viewModel;
    private string _lastPageTitle = string.Empty;

    public TaskPageView()
    {
        InitializeComponent();
        DataContextChanged += OnDataContextChanged;
        _pageTransitionTimer.Tick += OnPageTransitionTimerTick;
        SetViewModel(DataContext as MainViewModel);
    }

    public void FocusAddTask()
    {
        TaskList.FocusAddTask();
    }

    private void OnDataContextChanged(object? sender, EventArgs e) => SetViewModel(DataContext as MainViewModel);

    private void SetViewModel(MainViewModel? viewModel)
    {
        if (_viewModel is not null)
            _viewModel.PropertyChanged -= OnViewModelPropertyChanged;

        _viewModel = viewModel;
        _lastPageTitle = viewModel?.PageTitle ?? string.Empty;

        if (_viewModel is not null)
            _viewModel.PropertyChanged += OnViewModelPropertyChanged;
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(MainViewModel.PageTitle) || _viewModel is null)
            return;

        var pageTitle = _viewModel.PageTitle;
        if (string.Equals(_lastPageTitle, pageTitle, StringComparison.Ordinal))
            return;

        _lastPageTitle = pageTitle;
        PageRoot.Classes.Remove("pageChanging");
        Dispatcher.UIThread.Post(() => PageRoot.Classes.Add("pageChanging"));
        _pageTransitionTimer.Stop();
        _pageTransitionTimer.Start();
    }

    private void OnPageTransitionTimerTick(object? sender, EventArgs e)
    {
        _pageTransitionTimer.Stop();
        PageRoot.Classes.Remove("pageChanging");
    }
}
