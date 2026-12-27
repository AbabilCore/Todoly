using System;
using System.Collections.ObjectModel;
using Avalonia.Media;
using ReactiveUI;
using Todoly.Services;

namespace Todoly.ViewModels;

public sealed class TaskGroupViewModel : ViewModelBase
{
    private bool _isExpanded;
    private readonly Action<TaskGroupViewModel>? _onToggled;

    public TaskGroupViewModel(
        string header,
        bool showHeader = true,
        bool isListHeader = false,
        bool isCompletedSection = false,
        bool isDateHeader = false,
        bool isCollapsible = false,
        bool isExpanded = true,
        IBrush? headerIconBackground = null,
        IBrush? headerIconForeground = null,
        Geometry? headerIcon = null,
        string? countText = null,
        Action<TaskGroupViewModel>? onToggled = null)
    {
        Header = header;
        ShowHeader = showHeader;
        IsListHeader = isListHeader;
        IsCompletedSection = isCompletedSection;
        IsDateHeader = isDateHeader;
        IsCollapsible = isCollapsible;
        _isExpanded = isExpanded;
        HeaderIconBackground = headerIconBackground ?? Brushes.Transparent;
        HeaderIconForeground = headerIconForeground ?? Brushes.White;
        HeaderIcon = headerIcon;
        CountText = countText ?? string.Empty;
        _onToggled = onToggled;

        ToggleExpandedCommand = new RelayCommand(ToggleExpanded);
    }

    public string Header { get; }
    public bool ShowHeader { get; }
    public bool IsListHeader { get; }
    public bool IsCompletedSection { get; }
    public bool IsDateHeader { get; }
    public bool IsCollapsible { get; }
    public bool IsExpanded => _isExpanded;
    public IBrush HeaderIconBackground { get; }
    public IBrush HeaderIconForeground { get; }
    public Geometry? HeaderIcon { get; }
    public string CountText { get; }
    public bool HasCount => !string.IsNullOrEmpty(CountText);
    public bool HasHeaderIcon => IsListHeader || IsCompletedSection;
    public Geometry HeaderIconGeometry => HeaderIcon ?? AppIcons.Get("folder");
    public Geometry ChevronGeometry => AppIcons.Get(_isExpanded ? "chevron-down" : "chevron-right");
    public bool IsBodyVisible => !IsCollapsible || _isExpanded;
    public bool HasTasks => Tasks.Count > 0;

    public ObservableCollection<TaskItemViewModel> Tasks { get; } = new();
    public RelayCommand ToggleExpandedCommand { get; }

    public void ToggleExpanded()
    {
        if (!IsCollapsible)
            return;

        _isExpanded = !_isExpanded;
        this.RaisePropertyChanged(nameof(IsExpanded));
        this.RaisePropertyChanged(nameof(IsBodyVisible));
        this.RaisePropertyChanged(nameof(ChevronGeometry));
        _onToggled?.Invoke(this);
    }
}
