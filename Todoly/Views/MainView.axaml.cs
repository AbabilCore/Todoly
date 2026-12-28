using System;
using System.ComponentModel;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Todoly.Models;
using Todoly.ViewModels;

namespace Todoly.Views;

public partial class MainView : UserControl
{
    private const double CompactBreakpoint = 900;

    private bool _isCompact;
    private bool _layoutApplied;
    private bool _desktopSidebarVisible = true;
    private MainViewModel? _viewModel;
    private TopLevel? _topLevel;

    public MainView()
    {
        InitializeComponent();

        // Keep content clear of phone notches / status bars where the platform reports insets.
        TopLevel.SetAutoSafeAreaPadding(Root, true);

        SizeChanged += (_, _) => UpdateLayoutMode();
        DataContextChanged += (_, _) => AttachViewModel(DataContext as MainViewModel);
        Sidebar.SearchSubmitted += OnSearchSubmitted;

        AttachViewModel(DataContext as MainViewModel);
    }

    private MainViewModel? Vm => DataContext as MainViewModel;

    private void AttachViewModel(MainViewModel? viewModel)
    {
        if (_viewModel is not null)
        {
            _viewModel.PropertyChanged -= OnViewModelPropertyChanged;
            _viewModel.SearchRequested -= OnSearchRequested;
        }

        _viewModel = viewModel;

        if (_viewModel is not null)
        {
            _viewModel.PropertyChanged += OnViewModelPropertyChanged;
            _viewModel.SearchRequested += OnSearchRequested;
        }

        UpdateLayoutMode();
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _topLevel = TopLevel.GetTopLevel(this);
        if (_topLevel is not null)
            _topLevel.BackRequested += OnBackRequested;
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        if (_topLevel is not null)
        {
            _topLevel.BackRequested -= OnBackRequested;
            _topLevel = null;
        }

        base.OnDetachedFromVisualTree(e);
    }

    private void UpdateLayoutMode()
    {
        var width = Bounds.Width;
        if (width <= 0)
            return;

        var compact = width < CompactBreakpoint;
        if (_layoutApplied && compact == _isCompact)
        {
            UpdateScrim();
            return;
        }

        var wasCompact = _isCompact;
        _isCompact = compact;
        _layoutApplied = true;

        if (compact)
        {
            if (!wasCompact && _viewModel is not null)
            {
                _desktopSidebarVisible = _viewModel.IsSidebarVisible;
                _viewModel.IsSidebarVisible = false;
            }

            Root.Classes.Remove("desktop");
            Root.Classes.Add("mobile");
            Grid.SetColumn(ContentHost, 0);
            Grid.SetColumnSpan(ContentHost, 2);
        }
        else
        {
            Root.Classes.Remove("mobile");
            Root.Classes.Add("desktop");
            Grid.SetColumn(ContentHost, 1);
            Grid.SetColumnSpan(ContentHost, 1);

            if (wasCompact && _viewModel is not null)
                _viewModel.IsSidebarVisible = _desktopSidebarVisible;
        }

        if (_viewModel is not null)
            _viewModel.IsCompactLayout = compact;

        UpdateScrim();
    }

    private void UpdateScrim()
    {
        SidebarScrim.IsVisible = _isCompact && _viewModel?.IsSidebarVisible == true;
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MainViewModel.IsSidebarVisible))
        {
            UpdateScrim();
            return;
        }

        if (_isCompact &&
            e.PropertyName == nameof(MainViewModel.HasSelectedTask) &&
            _viewModel?.HasSelectedTask == true)
        {
            _viewModel.IsSidebarVisible = false;
        }
    }

    private void OnSearchRequested()
    {
        if (Vm is { } vm)
            Dispatcher.UIThread.Post(() => FocusSearch(vm), DispatcherPriority.Input);
    }

    private void OnSearchSubmitted(object? sender, EventArgs e)
    {
        if (_isCompact && Vm is { } vm)
            vm.IsSidebarVisible = false;
    }

    private void SidebarScrim_PointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (Vm is { } vm)
            vm.IsSidebarVisible = false;
        e.Handled = true;
    }

    private void OnBackRequested(object? sender, RoutedEventArgs e)
    {
        var vm = Vm;
        if (vm is null)
            return;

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

        if (_isCompact && vm.IsSidebarVisible)
        {
            vm.IsSidebarVisible = false;
            e.Handled = true;
            return;
        }

        if (vm.HasSearchQuery)
        {
            vm.SearchQuery = string.Empty;
            e.Handled = true;
        }
    }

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

            if (_isCompact && vm.IsSidebarVisible)
            {
                vm.IsSidebarVisible = false;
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
        vm.ListEditorDialog.IsOpen || vm.SmartAppearanceDialog.IsOpen || vm.DateDialog.IsOpen ||
        vm.RepeatDialog.IsOpen || vm.ConfirmDialog.IsOpen || vm.AboutDialog.IsOpen;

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

        if (vm.SmartAppearanceDialog.IsOpen)
        {
            vm.SmartAppearanceDialog.Close();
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
