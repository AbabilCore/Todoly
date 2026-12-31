using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using Avalonia.Media;
using ReactiveUI;
using Todoly.Services;

namespace Todoly.ViewModels;

public sealed class TaskGroupViewModel : ViewModelBase
{
    private bool _isExpanded;
    private string _header;
    private Geometry? _headerIcon;
    private IBrush _headerIconBackground;
    private IBrush _headerIconForeground;
    private string _countText;
    private Action<TaskGroupViewModel>? _onToggled;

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
        Action<TaskGroupViewModel>? onToggled = null,
        string? key = null)
    {
        _header = header;
        ShowHeader = showHeader;
        IsListHeader = isListHeader;
        IsCompletedSection = isCompletedSection;
        IsDateHeader = isDateHeader;
        IsCollapsible = isCollapsible;
        Key = key ?? header;
        _isExpanded = isExpanded;
        _headerIconBackground = headerIconBackground ?? Brushes.Transparent;
        _headerIconForeground = headerIconForeground ?? Brushes.White;
        _headerIcon = headerIcon;
        _countText = countText ?? string.Empty;
        _onToggled = onToggled;

        ToggleExpandedCommand = new RelayCommand(ToggleExpanded);
    }

    public string Header
    {
        get => _header;
        private set => this.RaiseAndSetIfChanged(ref _header, value);
    }

    public string Key { get; }
    public bool ShowHeader { get; }
    public bool IsListHeader { get; }
    public bool IsCompletedSection { get; }
    public bool IsDateHeader { get; }
    public bool IsCollapsible { get; }
    public bool IsExpanded => _isExpanded;

    public Geometry? HeaderIcon
    {
        get => _headerIcon;
        private set
        {
            if (ReferenceEquals(_headerIcon, value))
                return;
            _headerIcon = value;
            this.RaisePropertyChanged(nameof(HeaderIcon));
            this.RaisePropertyChanged(nameof(HeaderIconGeometry));
        }
    }

    public IBrush HeaderIconBackground
    {
        get => _headerIconBackground;
        private set => this.RaiseAndSetIfChanged(ref _headerIconBackground, value);
    }

    public IBrush HeaderIconForeground
    {
        get => _headerIconForeground;
        private set => this.RaiseAndSetIfChanged(ref _headerIconForeground, value);
    }

    public string CountText
    {
        get => _countText;
        private set
        {
            if (_countText == value)
                return;
            _countText = value;
            this.RaisePropertyChanged(nameof(CountText));
            this.RaisePropertyChanged(nameof(HasCount));
        }
    }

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

    /// <summary>
    /// Updates this group from a freshly computed snapshot without replacing the
    /// group or its task rows, so existing controls keep their state and do not flicker.
    /// </summary>
    public void SyncFrom(TaskGroupViewModel source)
    {
        Header = source.Header;
        HeaderIcon = source.HeaderIcon;
        HeaderIconBackground = source.HeaderIconBackground;
        HeaderIconForeground = source.HeaderIconForeground;
        CountText = source.CountText;
        _onToggled = source._onToggled;

        if (_isExpanded != source._isExpanded)
        {
            _isExpanded = source._isExpanded;
            this.RaisePropertyChanged(nameof(IsExpanded));
            this.RaisePropertyChanged(nameof(IsBodyVisible));
            this.RaisePropertyChanged(nameof(ChevronGeometry));
        }

        SyncTasks(source.Tasks);
    }

    private void SyncTasks(IReadOnlyList<TaskItemViewModel> desired)
    {
        var desiredSet = new HashSet<TaskItemViewModel>(desired);
        for (var index = Tasks.Count - 1; index >= 0; index--)
        {
            if (!desiredSet.Contains(Tasks[index]))
                Tasks.RemoveAt(index);
        }

        for (var index = 0; index < desired.Count; index++)
        {
            var item = desired[index];
            var currentIndex = Tasks.IndexOf(item);
            if (currentIndex < 0)
                Tasks.Insert(index, item);
            else if (currentIndex != index)
                Tasks.Move(currentIndex, index);
        }

        this.RaisePropertyChanged(nameof(HasTasks));
    }
}
