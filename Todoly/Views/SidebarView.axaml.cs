using System;
using System.Collections.Specialized;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Todoly.ViewModels;

namespace Todoly.Views;

public partial class SidebarView : UserControl
{
    private static readonly DataFormat<string> SidebarItemFormat =
        DataFormat.CreateInProcessFormat<string>("todoly-sidebar-item");
    private MainViewModel? _viewModel;

    public SidebarView()
    {
        InitializeComponent();
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        if (_viewModel is not null)
            _viewModel.ListGroups.CollectionChanged -= OnListGroupsChanged;

        base.OnDataContextChanged(e);
        _viewModel = DataContext as MainViewModel;
        if (_viewModel is not null)
        {
            _viewModel.ListGroups.CollectionChanged += OnListGroupsChanged;
            SubscribeToGroupRenameRequests();
        }
    }

    private void OnListGroupsChanged(object? sender, NotifyCollectionChangedEventArgs e) => SubscribeToGroupRenameRequests();

    private void SubscribeToGroupRenameRequests()
    {
        if (_viewModel is null)
            return;

        foreach (var group in _viewModel.ListGroups)
        {
            group.RenameRequested -= OnGroupRenameRequested;
            group.RenameRequested += OnGroupRenameRequested;
        }
    }

    private void OnGroupRenameRequested(object? sender, EventArgs e)
    {
        if (sender is not ListGroupViewModel group)
            return;

        Dispatcher.UIThread.Post(() =>
        {
            var box = this.GetVisualDescendants().OfType<TextBox>()
                .FirstOrDefault(candidate => ReferenceEquals(candidate.DataContext, group));
            box?.Focus();
            box?.SelectAll();
        }, DispatcherPriority.Input);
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

    private void GroupNameBox_Loaded(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (sender is not TextBox box || box.DataContext is not ListGroupViewModel { IsEditingName: true })
            return;
        box.Focus();
        box.SelectAll();
    }

    private void GroupNameBox_KeyDown(object? sender, KeyEventArgs e)
    {
        if (sender is not TextBox { DataContext: ListGroupViewModel viewModel })
            return;

        if (e.Key == Key.Enter)
        {
            viewModel.SaveNameCommand.Execute(null);
            e.Handled = true;
        }
        else if (e.Key == Key.Escape)
        {
            viewModel.CancelRename();
            e.Handled = true;
        }
    }

    private const double DragThreshold = 8;
    private PointerPressedEventArgs? _dragStartArgs;
    private IPointer? _dragPointer;
    private string? _dragPayload;
    private Point _dragStartPosition;

    protected override void OnInitialized()
    {
        base.OnInitialized();
        AddHandler(InputElement.PointerPressedEvent, DragSource_PointerPressed, RoutingStrategies.Bubble, true);
        AddHandler(InputElement.PointerMovedEvent, DragSource_PointerMoved, RoutingStrategies.Bubble, true);
        AddHandler(InputElement.PointerReleasedEvent, DragSource_PointerReleased, RoutingStrategies.Bubble, true);
        AddHandler(DragDrop.DragOverEvent, DropTarget_DragOver, RoutingStrategies.Bubble, true);
        AddHandler(DragDrop.DropEvent, DropTarget_Drop, RoutingStrategies.Bubble, true);
    }

    private void DragSource_PointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
            return;

        var payload = GetDragPayload(e.Source);
        if (payload is null)
            return;

        _dragStartArgs = e;
        _dragPointer = e.Pointer;
        _dragPayload = payload;
        _dragStartPosition = e.GetPosition(this);
    }

    private async void DragSource_PointerMoved(object? sender, PointerEventArgs e)
    {
        if (_dragStartArgs is null || _dragPayload is null || !ReferenceEquals(e.Pointer, _dragPointer) ||
            !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
            return;

        var position = e.GetPosition(this);
        var x = position.X - _dragStartPosition.X;
        var y = position.Y - _dragStartPosition.Y;
        if (x * x + y * y < DragThreshold * DragThreshold)
            return;

        var pressArgs = _dragStartArgs;
        var payload = _dragPayload;
        _dragStartArgs = null;
        _dragPointer = null;
        _dragPayload = null;

        var transfer = new DataTransfer();
        transfer.Add(DataTransferItem.Create(SidebarItemFormat, payload));
        await DragDrop.DoDragDropAsync(pressArgs, transfer, DragDropEffects.Move);
    }

    private void DragSource_PointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (!ReferenceEquals(e.Pointer, _dragPointer))
            return;

        _dragStartArgs = null;
        _dragPointer = null;
        _dragPayload = null;
    }

    private static string? GetDragPayload(object? source)
    {
        string? payload = null;
        for (var visual = source as Visual; visual is not null; visual = visual.GetVisualParent())
        {
            if (visual is Button { Flyout: not null })
                return null;

            if (payload is not null)
                continue;

            payload = (visual as Control)?.DataContext switch
            {
                ListNavItemViewModel list => $"list|{list.List.Id}",
                ListGroupViewModel { IsEditingName: false } group => $"group|{group.Group.Id}",
                _ => null
            };
        }

        return payload;
    }

    private object? GetDropTarget(object? source)
    {
        for (var visual = source as Visual; visual is not null; visual = visual.GetVisualParent())
        {
            if (visual is not Control control)
                continue;

            if (control.DataContext is ListNavItemViewModel or ListGroupViewModel)
                return control.DataContext;

            if (control is ItemsControl items && _viewModel is not null &&
                ReferenceEquals(control.DataContext, _viewModel) &&
                ReferenceEquals(items.ItemsSource, _viewModel.UngroupedListItems))
                return _viewModel;
        }

        return null;
    }

    private void DropTarget_DragOver(object? sender, DragEventArgs e)
    {
        var payload = e.DataTransfer.TryGetValue(SidebarItemFormat);
        var target = GetDropTarget(e.Source);
        var accepted = payload?.StartsWith("list|", StringComparison.Ordinal) == true
            ? target is MainViewModel or ListNavItemViewModel or ListGroupViewModel
            : payload?.StartsWith("group|", StringComparison.Ordinal) == true && target is ListGroupViewModel;
        e.DragEffects = accepted ? DragDropEffects.Move : DragDropEffects.None;
    }

    private void DropTarget_Drop(object? sender, DragEventArgs e)
    {
        var payload = e.DataTransfer.TryGetValue(SidebarItemFormat);
        var target = GetDropTarget(e.Source);
        if (payload is null || target is null)
            return;

        var supportedTarget = payload.StartsWith("list|", StringComparison.Ordinal)
            ? target is MainViewModel or ListNavItemViewModel or ListGroupViewModel
            : payload.StartsWith("group|", StringComparison.Ordinal) && target is ListGroupViewModel;
        if (!supportedTarget)
            return;

        _viewModel?.HandleSidebarDrop(payload, target);
        e.DragEffects = DragDropEffects.Move;
        e.Handled = true;
    }
}
