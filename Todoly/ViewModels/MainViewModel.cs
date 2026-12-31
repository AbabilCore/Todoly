using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Linq;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Avalonia.Threading;
using ReactiveUI;
using Todoly.Models;
using Todoly.Services;

namespace Todoly.ViewModels;

public sealed class MainViewModel : ViewModelBase
{
    private readonly AppState _state;
    private readonly List<TodoList> _lists = new();
    private readonly List<TaskItemViewModel> _allTaskItems = new();
    private readonly Dictionary<string, TaskItemViewModel> _taskItemsById = new();
    private readonly Dictionary<TaskItemViewModel, (DispatcherTimer Timer, int Version)> _completionTimers = new();
    private readonly DispatcherTimer _toastTimer;
    private int _completionCelebrationVersion;

    private SmartListKind? _selectedSmart = SmartListKind.MyDay;
    private TodoList? _selectedList;
    private bool _isSettingsView;
    private string _searchQuery = string.Empty;
    private TaskItemViewModel? _selectedTask;
    private bool _isSidebarVisible = true;
    private bool _isCompactLayout;
    private bool _isDark;
    private bool _initialized;

    private string _newTaskTitle = string.Empty;
    private bool _showSuggestions = true;
    private bool _isMyDayCompletedExpanded = true;
    private bool _isOtherCompletedExpanded;
    private int _myDayActiveCount;

    private bool _showMyDay;
    private bool _showImportant;
    private bool _showPlanned;
    private bool _showAll;
    private bool _showAssigned;
    private bool _reminderNotifications;
    private bool _dailySummary;
    private bool _completionChime = true;
    private bool _useSystemAccent;
    private bool _minimizeToTray = true;
    private bool _startWithSystem;
    private bool _mcpServerRunning;
    private bool _mcpServerManaged;
    private bool _mcpServerBusy;
    private string _mcpServerStatusText = "Checking MCP server status...";

    private TodoList? _editingList;
    private TaskItemViewModel? _dialogTask;

    private string _toastMessage = string.Empty;
    private bool _isToastVisible;
    private bool _hasToastAction;
    private Action? _undoAction;

    private IBrush _pageBackgroundBrush = Brushes.Transparent;
    private IBrush _pageAccentBrush = Brushes.Black;
    private IBrush _pageIconBrush = Brushes.Black;

    private DateTime _stateFileWriteTimeUtc = DateTime.MinValue;
    private long _stateFileLength = -1;
    private string? _backgroundBitmapKey;
    private Bitmap? _backgroundBitmap;
    private string? _backgroundBrushKey;
    private ImageBrush? _backgroundBrush;

    private static readonly string[] ViewPropertyNames =
    {
        nameof(IsSearchActive), nameof(HasSearchQuery), nameof(SearchResultCount), nameof(IsSettingsView), nameof(IsTaskPageActive),
        nameof(IsCustomListView), nameof(IsMyDayView), nameof(IsImportantView), nameof(IsPlannedView),
        nameof(IsAllView), nameof(IsAssignedView), nameof(IsSmartListView), nameof(IsMyDaySelected), nameof(IsImportantSelected),
        nameof(IsPlannedSelected), nameof(IsAllSelected), nameof(IsAssignedSelected), nameof(IsSettingsSelected),
        nameof(PageTitle), nameof(PageSubtitle), nameof(HasPageSubtitle), nameof(PageIconGeometry),
        nameof(PageAccentBrush), nameof(PageIconBrush), nameof(PageBackgroundBrush), nameof(HasPageMenu),
        nameof(SmartMyDayBrush), nameof(SmartImportantBrush), nameof(SmartPlannedBrush), nameof(SmartAllBrush), nameof(SmartAssignedBrush),
        nameof(SuggestionsMenuText), nameof(ShowSuggestions), nameof(ShowMyDayWelcome),
        nameof(MyDayWelcomeTitle), nameof(MyDayWelcomeMessage), nameof(ShowEmptyState),
        nameof(EmptyStateIcon), nameof(EmptyStateTitle), nameof(EmptyStateMessage),
        nameof(ShowSearchEmptyState), nameof(ShowAssignedEmptyState), nameof(EmptyStateIconGeometry), nameof(CanAddTask),
        nameof(AddTaskPlaceholder), nameof(HasGroups), nameof(HasSelectedTask), nameof(HasSelectedList),
        nameof(IsMyDayCompletedExpanded)
    };

    public MainViewModel()
    {
        _state = StateStore.Load();
        RecordStateFileStamp();

        // My Day is a fresh plan every calendar day, with today's due tasks included automatically.
        var today = DateTime.Today;
        var todayKey = today.ToString("yyyy-MM-dd");
        var isNewDay = !string.Equals(_state.LastOpenedDate, todayKey, StringComparison.Ordinal);
        var stateChanged = isNewDay || _state.Lists.Count == 0;
        if (isNewDay)
        {
            foreach (var task in _state.Tasks)
                task.IsMyDay = false;
            _state.LastOpenedDate = todayKey;
        }

        foreach (var task in _state.Tasks)
        {
            if (task.DueDate?.Date != today || task.IsMyDay)
                continue;
            task.IsMyDay = true;
            stateChanged = true;
        }

        _lists.AddRange(_state.Lists);
        EnsureDefaultListId();
        _showMyDay = _state.ShowMyDay;
        _showImportant = _state.ShowImportant;
        _showPlanned = _state.ShowPlanned;
        _showAll = _state.ShowAll;
        _showAssigned = _state.ShowAssigned;
        _reminderNotifications = _state.ReminderNotifications;
        _dailySummary = _state.DailySummary;
        _completionChime = _state.CompletionChime;
        _useSystemAccent = _state.UseSystemAccent;
        _minimizeToTray = _state.MinimizeToTray;
        _startWithSystem = _state.StartWithSystem;
        _isDark = string.Equals(_state.Theme, "Dark", StringComparison.OrdinalIgnoreCase);

        foreach (var list in _lists)
            ListItems.Add(new ListNavItemViewModel(list, SelectList, OpenEditList, DeleteList));
        RefreshSidebarGroups();

        BuildTaskItems();

        _toastTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(4) };
        _toastTimer.Tick += (_, _) => HideToast();

        ToggleSidebarCommand = new RelayCommand(() => IsSidebarVisible = !IsSidebarVisible);
        SelectMyDayCommand = new RelayCommand(() => SelectSmart(SmartListKind.MyDay));
        SelectImportantCommand = new RelayCommand(() => SelectSmart(SmartListKind.Important));
        SelectPlannedCommand = new RelayCommand(() => SelectSmart(SmartListKind.Planned));
        SelectAllCommand = new RelayCommand(() => SelectSmart(SmartListKind.All));
        SelectAssignedCommand = new RelayCommand(() => SelectSmart(SmartListKind.Assigned));
        SelectSettingsCommand = new RelayCommand(SelectSettings);
        OpenNewListCommand = new RelayCommand(OpenNewList);
        NewGroupCommand = new RelayCommand(CreateListGroup);
        OpenEditListCommand = new RelayCommand(OpenEditList);
        OpenEditSmartAppearanceCommand = new RelayCommand(OpenEditSmartAppearance);
        EditMyDayAppearanceCommand = new RelayCommand(() => OpenSmartAppearance(SmartListKind.MyDay));
        EditImportantAppearanceCommand = new RelayCommand(() => OpenSmartAppearance(SmartListKind.Important));
        EditPlannedAppearanceCommand = new RelayCommand(() => OpenSmartAppearance(SmartListKind.Planned));
        EditAllAppearanceCommand = new RelayCommand(() => OpenSmartAppearance(SmartListKind.All));
        EditAssignedAppearanceCommand = new RelayCommand(() => OpenSmartAppearance(SmartListKind.Assigned));
        DeleteListCommand = new RelayCommand(DeleteSelectedList);
        ToggleSuggestionsCommand = new RelayCommand(ToggleSuggestions);
        RefreshSuggestionsCommand = new RelayCommand(RefreshSuggestions);
        ClearSearchCommand = new RelayCommand(() => SearchQuery = string.Empty);
        UndoToastCommand = new RelayCommand(UndoToast);
        ToggleThemeCommand = new RelayCommand(ToggleTheme);
        OpenAboutCommand = new RelayCommand(() => AboutDialog.IsOpen = true);
        SetThemeCommand = new RelayCommand<string>(SetTheme);
        CloseDetailsCommand = new RelayCommand(CloseTaskDetails);
        OpenSearchCommand = new RelayCommand(OpenSearch);
        ToggleMcpServerCommand = new RelayCommand(ToggleMcpServer, () => CanToggleMcpServer);

        ListEditorDialog = new ListEditorDialogViewModel(OnListEditorSave);
        ListEditorDialog.PropertyChanged += OnListEditorDialogPropertyChanged;
        SmartAppearanceDialog = new SmartListAppearanceDialogViewModel(OnSmartAppearanceSave);
        DateDialog = new DatePickerDialogViewModel(OnDateDialogSave);
        DateDialog.PropertyChanged += OnDateDialogPropertyChanged;
        RepeatDialog = new RepeatDialogViewModel(OnRepeatDialogSave);
        RepeatDialog.PropertyChanged += OnRepeatDialogPropertyChanged;
        ConfirmDialog = new ConfirmDialogViewModel();
        AboutDialog = new AboutDialogViewModel();

        // Pick an initial view.
        _selectedSmart = FirstVisibleSmart() ?? SmartListKind.MyDay;
        if (!IsSmartVisible(_selectedSmart.Value) && _lists.Count > 0)
        {
            _selectedSmart = null;
            _selectedList = GetDefaultList();
        }

        if (Application.Current is not null)
        {
            Application.Current.ActualThemeVariantChanged += OnActualThemeVariantChanged;
            if (Application.Current.PlatformSettings is not null)
                Application.Current.PlatformSettings.ColorValuesChanged += OnPlatformColorValuesChanged;
        }

        AccentService.Initialize(_useSystemAccent);
        ApplyThemeInternal(rebuild: false);
        _initialized = true;
        if (stateChanged)
            Persist();
        RebuildView();
        if (IsDesktop)
            _ = RefreshMcpServerStatusAsync();

        if (IsDesktop && App.StartWithSystemChanged is { } setStartWithSystem)
        {
            var startupError = setStartWithSystem(_startWithSystem);
            if (startupError is not null)
                ShowToast(startupError);
        }
    }

    private void OnPlatformColorValuesChanged(object? sender, Avalonia.Platform.PlatformColorValues values)
    {
        if (_useSystemAccent)
            RebuildView();
    }

    private void OnActualThemeVariantChanged(object? sender, EventArgs e)
    {
        if (!_initialized || !string.Equals(_state.Theme, "System", StringComparison.OrdinalIgnoreCase))
            return;

        var dark = Application.Current?.ActualThemeVariant == ThemeVariant.Dark;
        if (dark == _isDark)
            return;

        _isDark = dark;
        foreach (var item in _allTaskItems)
            item.RefreshAll();

        this.RaisePropertyChanged(nameof(IsDarkEffective));
        this.RaisePropertyChanged(nameof(ThemeMenuText));
        RebuildView();
    }

    // ----- Collections -----

    public ObservableCollection<ListNavItemViewModel> ListItems { get; } = new();
    public ObservableCollection<ListNavItemViewModel> UngroupedListItems { get; } = new();
    public ObservableCollection<ListGroupViewModel> ListGroups { get; } = new();
    public ObservableCollection<TaskGroupViewModel> Groups { get; } = new();
    public ObservableCollection<TaskItemViewModel> Suggestions { get; } = new();
    public IReadOnlyList<TodoList> AllLists => _lists;

    // ----- Commands -----

    public RelayCommand ToggleSidebarCommand { get; }
    public RelayCommand SelectMyDayCommand { get; }
    public RelayCommand SelectImportantCommand { get; }
    public RelayCommand SelectPlannedCommand { get; }
    public RelayCommand SelectAllCommand { get; }
    public RelayCommand SelectAssignedCommand { get; }
    public RelayCommand SelectSettingsCommand { get; }
    public RelayCommand OpenNewListCommand { get; }
    public RelayCommand NewGroupCommand { get; }
    public RelayCommand OpenEditListCommand { get; }
    public RelayCommand OpenEditSmartAppearanceCommand { get; }
    public RelayCommand EditMyDayAppearanceCommand { get; }
    public RelayCommand EditImportantAppearanceCommand { get; }
    public RelayCommand EditPlannedAppearanceCommand { get; }
    public RelayCommand EditAllAppearanceCommand { get; }
    public RelayCommand EditAssignedAppearanceCommand { get; }
    public RelayCommand DeleteListCommand { get; }
    public RelayCommand ToggleSuggestionsCommand { get; }
    public RelayCommand RefreshSuggestionsCommand { get; }
    public RelayCommand ClearSearchCommand { get; }
    public RelayCommand UndoToastCommand { get; }
    public RelayCommand ToggleThemeCommand { get; }
    public RelayCommand OpenAboutCommand { get; }
    public RelayCommand<string> SetThemeCommand { get; }
    public RelayCommand CloseDetailsCommand { get; }
    public RelayCommand OpenSearchCommand { get; }
    public RelayCommand ToggleMcpServerCommand { get; }

    /// <summary>Raised when the UI should focus the sidebar search box.</summary>
    public event Action? SearchRequested;

    // ----- Dialogs -----

    public ListEditorDialogViewModel ListEditorDialog { get; }
    public SmartListAppearanceDialogViewModel SmartAppearanceDialog { get; }
    public DatePickerDialogViewModel DateDialog { get; }
    public RepeatDialogViewModel RepeatDialog { get; }
    public ConfirmDialogViewModel ConfirmDialog { get; }
    public AboutDialogViewModel AboutDialog { get; }

    // ----- Profile / sidebar -----

    public string UserName => _state.UserName;
    public string UserEmail => _state.UserEmail;
    public string UserInitials
    {
        get
        {
            var parts = _state.UserName.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 0)
                return "T";
            if (parts.Length == 1)
                return parts[0][..1].ToUpperInvariant();
            return (parts[0][..1] + parts[^1][..1]).ToUpperInvariant();
        }
    }

    public bool IsSidebarVisible
    {
        get => _isSidebarVisible;
        set => this.RaiseAndSetIfChanged(ref _isSidebarVisible, value);
    }

    /// <summary>
    /// True when the window is narrow (phones / small browser windows). The sidebar
    /// becomes an overlay drawer and the detail pane becomes a full-screen page.
    /// </summary>
    public bool IsCompactLayout
    {
        get => _isCompactLayout;
        set => this.RaiseAndSetIfChanged(ref _isCompactLayout, value);
    }

    private void CollapseSidebarForCompact()
    {
        if (_isCompactLayout)
            IsSidebarVisible = false;
    }

    private void OpenSearch()
    {
        IsSidebarVisible = true;
        SearchRequested?.Invoke();
    }

    public string DataFilePath => StateStore.DataFile;
    public string AppVersionText => "Offline-first task manager";
    public bool IsDesktop => Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime;
    public string McpServerStatusText => _mcpServerBusy
        ? "Updating MCP server..."
        : _mcpServerRunning
            ? _mcpServerManaged
                ? $"Running at {McpServerDefaults.Endpoint}"
                : "Running, but started outside Todoly and cannot be controlled here."
            : _mcpServerStatusText;
    public string McpServerButtonText => _mcpServerRunning
        ? _mcpServerManaged ? "Stop MCP server" : "MCP server running elsewhere"
        : "Start MCP server";
    public bool CanToggleMcpServer => !_mcpServerBusy && (!_mcpServerRunning || _mcpServerManaged);

    public bool MinimizeToTray
    {
        get => _minimizeToTray;
        set
        {
            if (_minimizeToTray == value)
                return;
            this.RaiseAndSetIfChanged(ref _minimizeToTray, value);
            _state.MinimizeToTray = value;
            Persist();
        }
    }

    private void ToggleMcpServer() => _ = ToggleMcpServerAsync();

    private async System.Threading.Tasks.Task ToggleMcpServerAsync()
    {
        if (!CanToggleMcpServer)
            return;

        _mcpServerBusy = true;
        RaiseMcpServerProperties();
        try
        {
            var status = _mcpServerRunning
                ? await McpServerController.StopAsync()
                : await McpServerController.StartAsync();
            ApplyMcpServerStatus(status);
            ShowToast(status.IsRunning ? "MCP server started" : "MCP server stopped");
        }
        catch (Exception exception) when (exception is ArgumentException or System.IO.IOException or UnauthorizedAccessException or
                                          InvalidOperationException or TimeoutException or System.Net.Http.HttpRequestException or
                                          System.Threading.Tasks.TaskCanceledException or System.ComponentModel.Win32Exception)
        {
            _mcpServerStatusText = $"Could not manage MCP server: {exception.Message}";
            this.RaisePropertyChanged(nameof(McpServerStatusText));
            ShowToast(_mcpServerStatusText);
        }
        finally
        {
            _mcpServerBusy = false;
            RaiseMcpServerProperties();
        }
    }

    private async System.Threading.Tasks.Task RefreshMcpServerStatusAsync()
    {
        try
        {
            ApplyMcpServerStatus(await McpServerController.GetStatusAsync());
        }
        catch (Exception exception) when (exception is System.IO.IOException or UnauthorizedAccessException or
                                          System.Text.Json.JsonException or System.Net.Http.HttpRequestException or
                                          System.Threading.Tasks.TaskCanceledException)
        {
            _mcpServerStatusText = $"Could not check MCP server status: {exception.Message}";
            this.RaisePropertyChanged(nameof(McpServerStatusText));
        }
    }

    private void ApplyMcpServerStatus(McpServerStatus status)
    {
        _mcpServerRunning = status.IsRunning;
        _mcpServerManaged = status.IsManaged;
        _mcpServerStatusText = status.IsRunning ? string.Empty : "Stopped. Start the server to connect MCP clients.";
        RaiseMcpServerProperties();
    }

    private void RaiseMcpServerProperties()
    {
        this.RaisePropertyChanged(nameof(McpServerStatusText));
        this.RaisePropertyChanged(nameof(McpServerButtonText));
        this.RaisePropertyChanged(nameof(CanToggleMcpServer));
        ToggleMcpServerCommand?.RaiseCanExecuteChanged();
    }

    public bool StartWithSystem
    {
        get => _startWithSystem;
        set
        {
            if (_startWithSystem == value)
                return;
            if (!IsDesktop || App.StartWithSystemChanged is not { } setStartWithSystem)
            {
                ShowToast("System startup settings are unavailable.");
                this.RaisePropertyChanged(nameof(StartWithSystem));
                return;
            }

            var error = setStartWithSystem(value);
            if (error is not null)
            {
                ShowToast(error);
                this.RaisePropertyChanged(nameof(StartWithSystem));
                return;
            }

            this.RaiseAndSetIfChanged(ref _startWithSystem, value);
            _state.StartWithSystem = value;
            Persist();
        }
    }

    public bool ShowMyDay
    {
        get => _showMyDay;
        set { if (_showMyDay == value) return; _showMyDay = value; _state.ShowMyDay = value; OnSmartVisibilityChanged(); }
    }

    public bool ShowImportant
    {
        get => _showImportant;
        set { if (_showImportant == value) return; _showImportant = value; _state.ShowImportant = value; OnSmartVisibilityChanged(); }
    }

    public bool ShowPlanned
    {
        get => _showPlanned;
        set { if (_showPlanned == value) return; _showPlanned = value; _state.ShowPlanned = value; OnSmartVisibilityChanged(); }
    }

    public bool ShowAll
    {
        get => _showAll;
        set { if (_showAll == value) return; _showAll = value; _state.ShowAll = value; OnSmartVisibilityChanged(); }
    }

    public bool ShowAssigned
    {
        get => _showAssigned;
        set { if (_showAssigned == value) return; _showAssigned = value; _state.ShowAssigned = value; OnSmartVisibilityChanged(); }
    }

    public bool ReminderNotifications
    {
        get => _reminderNotifications;
        set
        {
            if (_reminderNotifications == value)
                return;
            this.RaiseAndSetIfChanged(ref _reminderNotifications, value);
            _state.ReminderNotifications = value;
            Persist();
            App.ReminderNotificationsChanged?.Invoke(value);
        }
    }

    public bool DailySummary
    {
        get => _dailySummary;
        set { if (_dailySummary == value) return; this.RaiseAndSetIfChanged(ref _dailySummary, value); _state.DailySummary = value; Persist(); }
    }

    public bool CompletionChime
    {
        get => _completionChime;
        set
        {
            if (_completionChime == value)
                return;
            this.RaiseAndSetIfChanged(ref _completionChime, value);
            _state.CompletionChime = value;
            Persist();
        }
    }

    public bool UseSystemAccent
    {
        get => _useSystemAccent;
        set
        {
            if (_useSystemAccent == value)
                return;
            _useSystemAccent = value;
            _state.UseSystemAccent = value;
            AccentService.SetUseSystemAccent(value);
            this.RaisePropertyChanged(nameof(UseSystemAccent));
            this.RaisePropertyChanged(nameof(AccentSettingText));
            RebuildView();
            Persist();
        }
    }

    public string AccentSettingText => _useSystemAccent
        ? "Windows, Android, or Linux system accent"
        : "Blue fallback";

    // ----- Theme -----

    public bool IsLightTheme => string.Equals(_state.Theme, "Light", StringComparison.OrdinalIgnoreCase);
    public bool IsDarkTheme => string.Equals(_state.Theme, "Dark", StringComparison.OrdinalIgnoreCase);
    public bool IsSystemTheme => !IsLightTheme && !IsDarkTheme;
    public bool IsDarkEffective => _isDark;
    public string ThemeMenuText => _isDark ? "Switch to light mode" : "Switch to dark mode";

    public void SetTheme(string? theme)
    {
        var normalized = theme switch
        {
            "Dark" => "Dark",
            "System" => "System",
            _ => "Light"
        };
        if (string.Equals(_state.Theme, normalized, StringComparison.OrdinalIgnoreCase))
            return;
        _state.Theme = normalized;
        ApplyThemeInternal(rebuild: true);
        Persist();
    }

    private void ToggleTheme() => SetTheme(_isDark ? "Light" : "Dark");

    private void ApplyThemeInternal(bool rebuild)
    {
        var normalized = _state.Theme switch
        {
            "Dark" => "Dark",
            "System" => "System",
            _ => "Light"
        };

        ThemeVariant variant = normalized switch
        {
            "Dark" => ThemeVariant.Dark,
            "Light" => ThemeVariant.Light,
            _ => ThemeVariant.Default
        };

        if (Application.Current is not null)
            Application.Current.RequestedThemeVariant = variant;

        bool dark;
        if (variant == ThemeVariant.Dark)
            dark = true;
        else if (variant == ThemeVariant.Light)
            dark = false;
        else
            dark = Application.Current?.ActualThemeVariant == ThemeVariant.Dark;

        _isDark = dark;

        foreach (var item in _allTaskItems)
            item.RefreshAll();

        this.RaisePropertyChanged(nameof(IsLightTheme));
        this.RaisePropertyChanged(nameof(IsDarkTheme));
        this.RaisePropertyChanged(nameof(IsSystemTheme));
        this.RaisePropertyChanged(nameof(IsDarkEffective));
        this.RaisePropertyChanged(nameof(ThemeMenuText));

        if (rebuild)
            RebuildView();
    }

    // ----- Selection and view state -----

    public bool IsSearchActive => !string.IsNullOrWhiteSpace(_searchQuery);
    public bool HasSearchQuery => !string.IsNullOrEmpty(_searchQuery);
    public int SearchResultCount => Groups.Sum(g => g.Tasks.Count);
    public bool IsSettingsView => _isSettingsView;
    public bool IsTaskPageActive => !_isSettingsView;
    public bool IsCustomListView => !IsSearchActive && !IsSettingsView && _selectedList is not null;
    public bool IsMyDayView => !IsSearchActive && !IsSettingsView && _selectedList is null && _selectedSmart == SmartListKind.MyDay;
    public bool IsImportantView => !IsSearchActive && !IsSettingsView && _selectedList is null && _selectedSmart == SmartListKind.Important;
    public bool IsPlannedView => !IsSearchActive && !IsSettingsView && _selectedList is null && _selectedSmart == SmartListKind.Planned;
    public bool IsAllView => !IsSearchActive && !IsSettingsView && _selectedList is null && _selectedSmart == SmartListKind.All;
    public bool IsAssignedView => !IsSearchActive && !IsSettingsView && _selectedList is null && _selectedSmart == SmartListKind.Assigned;
    public bool IsSmartListView => !IsSearchActive && !IsSettingsView && _selectedList is null && _selectedSmart is not null;

    public bool IsMyDaySelected => !IsSearchActive && !IsSettingsView && _selectedList is null && _selectedSmart == SmartListKind.MyDay;
    public bool IsImportantSelected => !IsSearchActive && !IsSettingsView && _selectedList is null && _selectedSmart == SmartListKind.Important;
    public bool IsPlannedSelected => !IsSearchActive && !IsSettingsView && _selectedList is null && _selectedSmart == SmartListKind.Planned;
    public bool IsAllSelected => !IsSearchActive && !IsSettingsView && _selectedList is null && _selectedSmart == SmartListKind.All;
    public bool IsAssignedSelected => !IsSearchActive && !IsSettingsView && _selectedList is null && _selectedSmart == SmartListKind.Assigned;
    public bool IsSettingsSelected => !IsSearchActive && IsSettingsView;

    public string SearchQuery
    {
        get => _searchQuery;
        set
        {
            var next = value ?? string.Empty;
            if (_searchQuery == next)
                return;

            var wasSearching = IsSearchActive;
            _searchQuery = next;
            this.RaisePropertyChanged(nameof(SearchQuery));
            this.RaisePropertyChanged(nameof(HasSearchQuery));
            this.RaisePropertyChanged(nameof(IsSearchActive));

            if (!wasSearching && IsSearchActive)
                _isSettingsView = false;

            RebuildView();
        }
    }

    public string PageTitle
    {
        get
        {
            if (IsSearchActive)
                return "Search";
            if (IsSettingsView)
                return "Settings";
            if (_selectedList is not null)
                return _selectedList.Name;
            return _selectedSmart switch
            {
                SmartListKind.MyDay => "My Day",
                SmartListKind.Important => "Important",
                SmartListKind.Planned => "Planned",
                SmartListKind.All => "All",
                SmartListKind.Assigned => "Assigned to me",
                _ => "My Day"
            };
        }
    }

    public string PageSubtitle
    {
        get
        {
            if (IsSearchActive)
            {
                var count = Groups.Sum(g => g.Tasks.Count);
                return count == 1 ? "1 result" : $"{count} results";
            }
            if (IsMyDayView)
                return DateTime.Today.ToString("dddd, MMMM d");
            if (IsCustomListView && _selectedList is not null)
            {
                var active = _allTaskItems.Count(i => i.OwnerList == _selectedList && !i.IsCompleted);
                return active == 1 ? "1 task" : $"{active} tasks";
            }
            if (IsAllView)
            {
                var active = _allTaskItems.Count(i => !i.IsCompleted);
                return active == 1 ? "1 task across your lists" : $"{active} tasks across your lists";
            }
            return string.Empty;
        }
    }

    public bool HasPageSubtitle => !string.IsNullOrEmpty(PageSubtitle);

    public Geometry PageIconGeometry
    {
        get
        {
            if (IsSearchActive)
                return AppIcons.Get("search");
            if (IsSettingsView)
                return AppIcons.Get("settings");
            if (_selectedList is not null)
                return AppIcons.Get(_selectedList.IconKey);
            return _selectedSmart switch
            {
                SmartListKind.MyDay => AppIcons.Get("sun-simple"),
                SmartListKind.Important => AppIcons.Get("star"),
                SmartListKind.Planned => AppIcons.Get("calendar"),
                SmartListKind.All => AppIcons.Get("all"),
                SmartListKind.Assigned => AppIcons.Get("person"),
                _ => AppIcons.Get("sun")
            };
        }
    }

    private string CurrentBaseHex
    {
        get
        {
            if (IsSearchActive || IsSettingsView)
                return IsSettingsView ? "#5B5FC7" : "#486991";
            if (_selectedList is not null)
                return ListPalette.Hex(_selectedList.ColorKey);
            return _selectedSmart switch
            {
                SmartListKind.MyDay => GetSmartAppearance(SmartListKind.MyDay).ColorKey.Length > 0
                    ? ListPalette.Hex(GetSmartAppearance(SmartListKind.MyDay).ColorKey)
                    : AccentService.GetAccentColor(_isDark).ToString(),
                SmartListKind.Important => GetSmartHex(SmartListKind.Important, "#9A6A00"),
                SmartListKind.Planned => GetSmartHex(SmartListKind.Planned, "#107C10"),
                SmartListKind.All => GetSmartHex(SmartListKind.All, "#4B53BC"),
                SmartListKind.Assigned => GetSmartHex(SmartListKind.Assigned, "#038387"),
                _ => AccentService.GetAccentColor(_isDark).ToString()
            };
        }
    }

    public IBrush PageBackgroundBrush
    {
        get => _pageBackgroundBrush;
        private set => this.RaiseAndSetIfChanged(ref _pageBackgroundBrush, value);
    }

    public IBrush PageAccentBrush
    {
        get => _pageAccentBrush;
        private set => this.RaiseAndSetIfChanged(ref _pageAccentBrush, value);
    }

    public IBrush PageIconBrush
    {
        get => _pageIconBrush;
        private set => this.RaiseAndSetIfChanged(ref _pageIconBrush, value);
    }

    public IBrush SmartMyDayBrush => BrushFactory.Solid(GetSmartHex(SmartListKind.MyDay, AccentService.GetAccentColor(_isDark).ToString()));
    public IBrush SmartImportantBrush => BrushFactory.Solid(GetSmartHex(SmartListKind.Important, "#9A6A00"));
    public IBrush SmartPlannedBrush => BrushFactory.Solid(GetSmartHex(SmartListKind.Planned, "#107C10"));
    public IBrush SmartAllBrush => BrushFactory.Solid(GetSmartHex(SmartListKind.All, "#4B53BC"));
    public IBrush SmartAssignedBrush => BrushFactory.Solid(GetSmartHex(SmartListKind.Assigned, "#038387"));

    public bool HasPageMenu => !IsSearchActive && !IsSettingsView && (_selectedList is not null || _selectedSmart is not null);
    public bool HasSelectedList => _selectedList is not null;
    public string SuggestionsMenuText => _showSuggestions ? "Hide suggestions" : "Show suggestions";
    public bool ShowSuggestions => IsMyDayView && _showSuggestions && Suggestions.Count > 0;
    public bool ShowMyDayWelcome => IsMyDayView && _myDayActiveCount == 0;

    public string MyDayWelcomeTitle => Groups.Count == 0
        ? "Make today count"
        : "You're on a roll";

    public string MyDayWelcomeMessage => Groups.Count == 0
        ? "Add a task or pick a suggestion below to start planning your day."
        : "Everything on your My Day list is done. Add another task or enjoy the rest of your day.";

    public bool IsMyDayCompletedExpanded => _isMyDayCompletedExpanded;

    // ----- Empty states / suggestions / add bar -----

    public bool HasGroups => Groups.Count > 0;

    public bool ShowEmptyState => !IsSettingsView && !IsSearchActive && !IsMyDayView && !IsAssignedView && Groups.Count == 0;

    public bool ShowSearchEmptyState => IsSearchActive && Groups.Count == 0;

    public bool ShowAssignedEmptyState => IsAssignedView && Groups.Count == 0;

    public Geometry EmptyStateIconGeometry
    {
        get
        {
            if (IsAssignedView)
                return AppIcons.Get("person-add");
            return _selectedSmart switch
            {
                SmartListKind.Important => AppIcons.Get("star"),
                SmartListKind.Planned => AppIcons.Get("calendar-line"),
                SmartListKind.All => AppIcons.Get("all"),
                SmartListKind.Assigned => AppIcons.Get("person-add"),
                _ => _selectedList is not null ? AppIcons.Get(_selectedList.IconKey) : AppIcons.Get("all")
            };
        }
    }

    public string EmptyStateTitle
    {
        get
        {
            if (IsAssignedView)
                return "Nothing assigned to you";
            if (_selectedList is not null)
                return "No tasks yet";
            return _selectedSmart switch
            {
                SmartListKind.Important => "No important tasks",
                SmartListKind.Planned => "Nothing planned yet",
                SmartListKind.All => "No tasks yet",
                _ => "No tasks yet"
            };
        }
    }

    public string EmptyStateMessage
    {
        get
        {
            if (IsAssignedView)
                return "Tasks that someone assigns to you will show up here. Sharing and assignment arrive when online sync is added.";
            if (_selectedList is not null)
                return "Type in the box below and press Enter to add your first task.";
            return _selectedSmart switch
            {
                SmartListKind.Important => "Star a task to mark it as important and it will show up here.",
                SmartListKind.Planned => "Tasks with a due date or reminder will appear here so you can plan ahead.",
                SmartListKind.All => "Tasks from all of your lists will show up here. Add one below to get started.",
                _ => "Add a task below to get started."
            };
        }
    }

    // ----- Header used by the empty state (kept separate for clarity) -----
    public Geometry EmptyStateIcon => EmptyStateIconGeometry;

    public bool CanAddTask => IsMyDayView || IsImportantView || IsPlannedView || IsAllView || IsCustomListView;
    public string AddTaskPlaceholder => "Add a task";

    public string NewTaskTitle
    {
        get => _newTaskTitle;
        set => this.RaiseAndSetIfChanged(ref _newTaskTitle, value);
    }

    // ----- Details pane -----

    public TaskItemViewModel? SelectedTask
    {
        get => _selectedTask;
        private set
        {
            if (ReferenceEquals(_selectedTask, value))
                return;
            if (_selectedTask is not null)
                _selectedTask.IsSelected = false;
            _selectedTask = value;
            if (_selectedTask is not null)
                _selectedTask.IsSelected = true;
            this.RaisePropertyChanged(nameof(SelectedTask));
            this.RaisePropertyChanged(nameof(HasSelectedTask));
        }
    }

    public bool HasSelectedTask => _selectedTask is not null;

    public void OpenTask(TaskItemViewModel? item)
    {
        if (item is null)
            return;
        CollapseSidebarForCompact();
        SelectedTask = item;
    }

    public void CloseTaskDetails()
    {
        SelectedTask = null;
    }

    // ----- Toast -----

    public string ToastMessage
    {
        get => _toastMessage;
        private set => this.RaiseAndSetIfChanged(ref _toastMessage, value);
    }

    public bool IsToastVisible
    {
        get => _isToastVisible;
        private set => this.RaiseAndSetIfChanged(ref _isToastVisible, value);
    }

    public bool HasToastAction
    {
        get => _hasToastAction;
        private set => this.RaiseAndSetIfChanged(ref _hasToastAction, value);
    }

    public void ShowToast(string message, Action? undoAction = null)
    {
        _undoAction = undoAction;
        ToastMessage = message;
        HasToastAction = undoAction is not null;
        IsToastVisible = true;
        _toastTimer.Stop();
        _toastTimer.Start();
    }

    private void HideToast()
    {
        _toastTimer.Stop();
        IsToastVisible = false;
        HasToastAction = false;
        _undoAction = null;
    }

    private void UndoToast()
    {
        var action = _undoAction;
        HideToast();
        action?.Invoke();
    }

    // ----- Navigation commands -----

    private void ClearSearchForNavigation()
    {
        if (_searchQuery.Length == 0)
            return;
        _searchQuery = string.Empty;
        this.RaisePropertyChanged(nameof(SearchQuery));
        this.RaisePropertyChanged(nameof(HasSearchQuery));
        this.RaisePropertyChanged(nameof(IsSearchActive));
    }

    public void SelectSmart(SmartListKind kind)
    {
        if (!IsSmartVisible(kind))
            return;
        ClearSearchForNavigation();
        _isSettingsView = false;
        _selectedList = null;
        _selectedSmart = kind;
        CloseTaskDetails();
        RebuildView();
        CollapseSidebarForCompact();
    }

    public void SelectList(TodoList list)
    {
        if (!_lists.Contains(list))
            return;
        ClearSearchForNavigation();
        _isSettingsView = false;
        _selectedSmart = null;
        _selectedList = list;
        CloseTaskDetails();
        RebuildView();
        CollapseSidebarForCompact();
    }

    private void SelectSettings()
    {
        ClearSearchForNavigation();
        _isSettingsView = true;
        CloseTaskDetails();
        RebuildView();
        CollapseSidebarForCompact();
    }

    private bool IsSmartVisible(SmartListKind kind) => kind switch
    {
        SmartListKind.MyDay => _showMyDay,
        SmartListKind.Important => _showImportant,
        SmartListKind.Planned => _showPlanned,
        SmartListKind.All => _showAll,
        SmartListKind.Assigned => _showAssigned,
        _ => false
    };

    private SmartListKind? FirstVisibleSmart()
    {
        foreach (var kind in new[] { SmartListKind.MyDay, SmartListKind.Important, SmartListKind.Planned, SmartListKind.All, SmartListKind.Assigned })
        {
            if (IsSmartVisible(kind))
                return kind;
        }
        return null;
    }

    private void OnSmartVisibilityChanged()
    {
        if (!_initialized)
            return;

        Persist();

        if (!_isSettingsView && !IsSearchActive && _selectedList is null && _selectedSmart is SmartListKind current && !IsSmartVisible(current))
        {
            var next = FirstVisibleSmart();
            if (next.HasValue)
            {
                _selectedSmart = next;
            }
            else if (_lists.Count > 0)
            {
                _selectedSmart = null;
                _selectedList = GetDefaultList();
            }
            CloseTaskDetails();
            RebuildView();
        }
        else
        {
            RebuildView();
        }
    }

    private void ToggleSuggestions()
    {
        _showSuggestions = !_showSuggestions;
        this.RaisePropertyChanged(nameof(SuggestionsMenuText));
        RebuildView();
    }

    private void RefreshSuggestions()
    {
        RebuildView();
        ShowToast("Suggestions refreshed");
    }

    // ----- Add task -----

    public void AddTaskFromInput()
    {
        var title = NewTaskTitle.Trim();
        if (title.Length == 0)
            return;

        var targetList = _selectedList ?? GetDefaultList();
        var task = new TodoTask
        {
            ListId = targetList.Id,
            Title = title,
            CreatedAt = DateTime.Now
        };

        if (IsMyDayView)
            task.IsMyDay = true;
        else if (IsImportantView)
            task.IsImportant = true;
        else if (IsPlannedView)
        {
            task.DueDate = DateTime.Today;
            task.IsMyDay = true;
        }

        _state.Tasks.Add(task);
        var item = CreateTaskItem(task, targetList);
        _allTaskItems.Add(item);
        _taskItemsById[task.Id] = item;

        NewTaskTitle = string.Empty;
        Persist();
        RebuildView();
    }

    // ----- Task change handling -----

    private void OnTaskChanged(TaskItemViewModel item, TaskChangeKind kind)
    {
        switch (kind)
        {
            case TaskChangeKind.CloseRequested:
                CloseTaskDetails();
                break;

            case TaskChangeKind.Deleted:
                DeleteTask(item);
                break;

            case TaskChangeKind.Completed:
                Persist();
                PlayCompletionChime();
                // Keep the row in place briefly so the check pop, sparks and flash can play,
                // then regroup it into the Completed section.
                ScheduleCompletionCelebrationEnd(item, rebuildWhenDone: true);
                ShowToast("Task completed", () =>
                {
                    CancelCompletionCelebration(item);
                    item.ApplyCompletedStateSilently(false);
                    Persist();
                    RebuildView();
                    ShowToast("Task restored");
                });
                break;

            case TaskChangeKind.Uncompleted:
                CancelCompletionCelebration(item);
                Persist();
                RebuildView();
                break;

            case TaskChangeKind.RepeatRescheduled:
                Persist();
                PlayCompletionChime();
                RebuildView();
                ScheduleCompletionCelebrationEnd(item, rebuildWhenDone: false);
                ShowToast($"Repeating task rescheduled · next due {item.DueDateText}");
                break;

            case TaskChangeKind.MyDay:
                Persist();
                RebuildView();
                ShowToast(item.IsMyDay ? "Added to My Day" : "Removed from My Day");
                break;

            case TaskChangeKind.Moved:
                Persist();
                RebuildView();
                ShowToast($"Moved to {item.ListName}");
                break;

            default:
                Persist();
                // General edits (title, notes, steps, dates...) don't reshuffle most views.
                // Rebuilding there would regenerate every row on each keystroke and drop
                // scroll position / focus, so only rebuild where grouping actually depends on it.
                if (IsMyDayView || IsPlannedView || IsSearchActive)
                    RebuildView();
                else
                    RaiseViewState();
                break;
        }
    }

    private void OnTaskDetailAction(TaskItemViewModel item, TaskDetailAction action)
    {
        _dialogTask = item;
        switch (action)
        {
            case TaskDetailAction.EditDueDate:
                DateDialog.OpenForDueDate(item.Task);
                break;
            case TaskDetailAction.EditReminder:
                DateDialog.OpenForReminder(item.Task);
                break;
            case TaskDetailAction.EditRepeat:
                RepeatDialog.Open(item.Task.RepeatKey, item.Task.Title);
                break;
        }
    }

    private void PlayCompletionChime()
    {
        if (_completionChime)
            ChimeService.PlayCompletion();
    }

    private void ScheduleCompletionCelebrationEnd(TaskItemViewModel item, bool rebuildWhenDone)
    {
        StopCompletionTimer(item);
        var version = ++_completionCelebrationVersion;
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(rebuildWhenDone ? 650 : 700) };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            if (!_completionTimers.TryGetValue(item, out var current) || current.Version != version)
                return;

            _completionTimers.Remove(item);
            item.EndCompletionCelebration();

            if (rebuildWhenDone && item.IsCompleted && IsInActiveGroup(item))
                RebuildView();
        };
        _completionTimers[item] = (timer, version);
        timer.Start();
    }

    private void CancelCompletionCelebration(TaskItemViewModel item)
    {
        StopCompletionTimer(item);
        item.EndCompletionCelebration();
    }

    private void StopCompletionTimer(TaskItemViewModel item)
    {
        if (_completionTimers.Remove(item, out var existing))
            existing.Timer.Stop();
    }

    private bool IsInActiveGroup(TaskItemViewModel item) =>
        Groups.Any(group => !group.IsCompletedSection && group.Tasks.Contains(item));

    private void DeleteTask(TaskItemViewModel item)
    {
        CancelCompletionCelebration(item);
        var listIndex = _allTaskItems.IndexOf(item);
        var stateIndex = _state.Tasks.IndexOf(item.Task);
        if (listIndex < 0 || stateIndex < 0)
            return;

        if (ReferenceEquals(_selectedTask, item))
            CloseTaskDetails();

        _allTaskItems.RemoveAt(listIndex);
        _state.Tasks.RemoveAt(stateIndex);
        _taskItemsById.Remove(item.Task.Id);
        Persist();
        RebuildView();

        ShowToast("Task deleted", () =>
        {
            var insertListIndex = Math.Clamp(listIndex, 0, _allTaskItems.Count);
            _allTaskItems.Insert(insertListIndex, item);
            var insertStateIndex = Math.Clamp(stateIndex, 0, _state.Tasks.Count);
            _state.Tasks.Insert(insertStateIndex, item.Task);
            _taskItemsById[item.Task.Id] = item;
            Persist();
            RebuildView();
            ShowToast("Task restored");
        });
    }

    public void MoveTaskToList(TaskItemViewModel item, TodoList target)
    {
        if (ReferenceEquals(item.OwnerList, target))
            return;
        item.MoveToList(target);
    }

    // ----- List editing / deletion -----

    public void HandleSidebarDrop(string draggedItem, object? targetItem)
    {
        var parts = draggedItem.Split('|', 2);
        if (parts.Length != 2)
            return;

        if (parts[0] == "group" && targetItem is ListGroupViewModel targetGroup)
        {
            ReorderListGroup(parts[1], targetGroup.Group.Id);
            return;
        }

        if (parts[0] != "list")
            return;

        var sourceList = _lists.FirstOrDefault(list => list.Id == parts[1]);
        if (sourceList is null)
            return;

        switch (targetItem)
        {
            case ListGroupViewModel groupTarget:
                MoveListToGroup(sourceList, groupTarget.Group.Id, null);
                break;
            case ListNavItemViewModel listTarget:
                MoveListToGroup(sourceList, listTarget.List.GroupId, listTarget.List.Id);
                break;
            case MainViewModel:
                MoveListToGroup(sourceList, string.Empty, null);
                break;
        }
    }

    private void MoveListToGroup(TodoList source, string groupId, string? beforeListId)
    {
        if (source.GroupId == groupId && (beforeListId is null || source.Id == beforeListId))
            return;

        var oldGroupId = source.GroupId;
        source.GroupId = groupId;
        var destination = _lists.Where(list => list.GroupId == groupId && list.Id != source.Id)
            .OrderBy(list => list.SortOrder).ThenBy(list => list.CreatedAt).ToList();
        var insertIndex = beforeListId is null
            ? destination.Count
            : destination.FindIndex(list => list.Id == beforeListId);
        if (insertIndex < 0)
            insertIndex = destination.Count;
        destination.Insert(insertIndex, source);
        for (var index = 0; index < destination.Count; index++)
            destination[index].SortOrder = index;

        var previousGroupLists = _lists.Where(list => list.GroupId == oldGroupId && list.Id != source.Id)
            .OrderBy(list => list.SortOrder).ThenBy(list => list.CreatedAt).ToList();
        for (var index = 0; index < previousGroupLists.Count; index++)
            previousGroupLists[index].SortOrder = index;

        RefreshSidebarGroups();
        Persist();
    }

    private void ReorderListGroup(string sourceId, string targetId)
    {
        if (sourceId == targetId)
            return;

        var groups = _state.ListGroups.OrderBy(group => group.SortOrder).ThenBy(group => group.CreatedAt).ToList();
        var sourceIndex = groups.FindIndex(group => group.Id == sourceId);
        var targetIndex = groups.FindIndex(group => group.Id == targetId);
        if (sourceIndex < 0 || targetIndex < 0)
            return;

        var source = groups[sourceIndex];
        groups.RemoveAt(sourceIndex);
        targetIndex = groups.FindIndex(group => group.Id == targetId);
        groups.Insert(targetIndex, source);
        for (var index = 0; index < groups.Count; index++)
            groups[index].SortOrder = index;

        RefreshSidebarGroups();
        Persist();
    }

    private void OpenNewList() => OpenNewList(string.Empty);

    private void OpenNewList(string groupId)
    {
        CollapseSidebarForCompact();
        _editingList = null;
        ListEditorDialog.OpenCreate(_state.ListGroups, groupId);
    }

    private void CreateListGroup()
    {
        var name = "New group";
        var suffix = 2;
        while (_state.ListGroups.Any(group => string.Equals(group.Name, name, StringComparison.OrdinalIgnoreCase)))
            name = $"New group {suffix++}";

        var group = new TodoListGroup { Name = name, SortOrder = _state.ListGroups.Count, CreatedAt = DateTime.Now };
        _state.ListGroups.Add(group);
        RefreshSidebarGroups(group.Id);
        Persist();
    }

    private void RefreshSidebarGroups(string? editingGroupId = null)
    {
        UngroupedListItems.Clear();
        ListGroups.Clear();

        foreach (var group in _state.ListGroups.OrderBy(group => group.SortOrder).ThenBy(group => group.CreatedAt))
        {
            var groupViewModel = new ListGroupViewModel(
                group,
                string.Equals(group.Id, editingGroupId, StringComparison.Ordinal),
                viewModel =>
                {
                    group.IsCollapsed = !group.IsCollapsed;
                    viewModel.RefreshExpanded();
                    Persist();
                },
                CommitListGroupName,
                viewModel => DeleteListGroup(viewModel.Group),
                viewModel => OpenNewList(viewModel.Group.Id));

            foreach (var listItem in ListItems.Where(item => item.List.GroupId == group.Id)
                         .OrderBy(item => item.List.SortOrder).ThenBy(item => item.List.CreatedAt))
                groupViewModel.Lists.Add(listItem);
            ListGroups.Add(groupViewModel);
        }

        var validGroupIds = _state.ListGroups.Select(group => group.Id).ToHashSet(StringComparer.Ordinal);
        foreach (var listItem in ListItems)
        {
            if (!validGroupIds.Contains(listItem.List.GroupId))
            {
                listItem.List.GroupId = string.Empty;
                UngroupedListItems.Add(listItem);
            }
        }

        var orderedUngrouped = UngroupedListItems.OrderBy(item => item.List.SortOrder)
            .ThenBy(item => item.List.CreatedAt).ToList();
        UngroupedListItems.Clear();
        foreach (var item in orderedUngrouped)
            UngroupedListItems.Add(item);
    }

    private void CommitListGroupName(ListGroupViewModel groupViewModel)
    {
        if (!groupViewModel.IsEditingName)
        {
            groupViewModel.BeginRename();
            return;
        }

        var name = groupViewModel.NameDraft.Trim();
        if (name.Length == 0)
        {
            groupViewModel.CancelRename();
            ShowToast("A group needs a name");
            return;
        }
        if (name.Length > 60)
            name = name[..60];
        if (_state.ListGroups.Any(group => group.Id != groupViewModel.Group.Id &&
                string.Equals(group.Name, name, StringComparison.OrdinalIgnoreCase)))
        {
            groupViewModel.CancelRename();
            ShowToast("A group with that name already exists");
            return;
        }

        groupViewModel.FinishRename(name);
        Persist();
    }

    private void DeleteListGroup(TodoListGroup group)
    {
        if (!_state.ListGroups.Contains(group))
            return;

        var listCount = _lists.Count(list => list.GroupId == group.Id);
        var message = listCount == 0
            ? $"Delete “{group.Name}”?"
            : $"Delete “{group.Name}”? Its {listCount} {(listCount == 1 ? "list will" : "lists will")} remain and move out of the group.";
        ConfirmDialog.Open("Delete group?", message, "Delete group", () => DeleteListGroupCore(group));
    }

    private void DeleteListGroupCore(TodoListGroup group)
    {
        foreach (var list in _lists.Where(list => list.GroupId == group.Id))
            list.GroupId = string.Empty;
        _state.ListGroups.Remove(group);
        RefreshSidebarGroups();
        Persist();
        ShowToast("Group deleted");
    }

    private void OpenEditSmartAppearance()
    {
        if (_selectedSmart is not SmartListKind kind)
            return;

        var title = kind switch
        {
            SmartListKind.MyDay => "My Day",
            SmartListKind.Important => "Important",
            SmartListKind.Planned => "Planned",
            SmartListKind.All => "All",
            SmartListKind.Assigned => "Assigned to me",
            _ => "Smart list"
        };

        OpenSmartAppearance(kind, title);
    }

    private void OpenSmartAppearance(SmartListKind kind)
    {
        var title = kind switch
        {
            SmartListKind.MyDay => "My Day",
            SmartListKind.Important => "Important",
            SmartListKind.Planned => "Planned",
            SmartListKind.All => "All",
            SmartListKind.Assigned => "Assigned to me",
            _ => "Smart list"
        };
        OpenSmartAppearance(kind, title);
    }

    private void OpenSmartAppearance(SmartListKind kind, string title)
    {
        SmartAppearanceDialog.Open(title, kind.ToString(), GetSmartAppearance(kind));
    }

    private void OnSmartAppearanceSave(SmartListAppearanceDraft draft)
    {
        if (_selectedSmart is not SmartListKind kind)
            return;

        var key = kind.ToString();
        var appearance = GetSmartAppearance(kind);
        var oldPath = appearance.BackgroundImagePath;
        if (!string.Equals(oldPath, draft.BackgroundImagePath, StringComparison.OrdinalIgnoreCase))
            StateStore.DeleteBackground(oldPath);

        appearance.ColorKey = draft.ColorKey;
        appearance.BackgroundImagePath = draft.BackgroundImagePath;
        _state.SmartListAppearances[key] = appearance;
        SmartAppearanceDialog.Close();
        Persist();
        RebuildView();
    }

    private SmartListAppearance GetSmartAppearance(SmartListKind kind)
    {
        var key = kind.ToString();
        if (!_state.SmartListAppearances.TryGetValue(key, out var appearance) || appearance is null)
        {
            appearance = new SmartListAppearance();
            _state.SmartListAppearances[key] = appearance;
        }
        return appearance;
    }

    private string GetSmartHex(SmartListKind kind, string fallback)
    {
        var colorKey = GetSmartAppearance(kind).ColorKey;
        return string.IsNullOrEmpty(colorKey) ? fallback : ListPalette.Hex(colorKey);
    }

    private void OpenEditList()
    {
        if (_selectedList is not null)
            OpenEditList(_selectedList);
    }

    private void OpenEditList(TodoList list)
    {
        if (!_lists.Contains(list))
            return;
        CollapseSidebarForCompact();
        _editingList = list;
        ListEditorDialog.OpenEdit(list, _state.ListGroups);
    }

    private void OnListEditorDialogPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ListEditorDialogViewModel.IsOpen) && !ListEditorDialog.IsOpen)
            _editingList = null;
    }

    private void OnListEditorSave(ListDraft draft)
    {
        if (_editingList is not null)
        {
            var list = _editingList;
            list.Name = draft.Name;
            list.GroupId = draft.GroupId;
            list.ColorKey = draft.ColorKey;
            list.IconKey = draft.IconKey;
            list.BackgroundImagePath = draft.BackgroundImagePath;
            ListEditorDialog.Close();
            _editingList = null;

            var nav = ListItems.FirstOrDefault(n => ReferenceEquals(n.List, list));
            nav?.Refresh();
            RefreshSidebarGroups();
            foreach (var item in _allTaskItems.Where(i => ReferenceEquals(i.OwnerList, list)))
                item.RefreshAll();
            Persist();
            RebuildView();
            return;
        }

        var newList = new TodoList
        {
            Name = draft.Name,
            GroupId = draft.GroupId,
            SortOrder = _lists.Count(list => list.GroupId == draft.GroupId),
            ColorKey = draft.ColorKey,
            IconKey = draft.IconKey,
            BackgroundImagePath = draft.BackgroundImagePath,
            CreatedAt = DateTime.Now
        };
        _state.Lists.Add(newList);
        _lists.Add(newList);
        ListItems.Add(new ListNavItemViewModel(newList, SelectList, OpenEditList, DeleteList));
        RefreshSidebarGroups();
        ListEditorDialog.Close();
        Persist();
        SelectList(newList);
    }

    private void DeleteSelectedList()
    {
        if (_selectedList is not null)
            DeleteList(_selectedList);
    }

    private void DeleteList(TodoList list)
    {
        if (!_lists.Contains(list))
            return;

        if (_lists.Count <= 1)
        {
            ShowToast("You need at least one list");
            return;
        }

        var count = _allTaskItems.Count(i => ReferenceEquals(i.OwnerList, list));
        var message = count switch
        {
            0 => $"“{list.Name}” is empty and will be permanently deleted.",
            1 => $"“{list.Name}” and its 1 task will be permanently deleted. This can't be undone.",
            _ => $"“{list.Name}” and its {count} tasks will be permanently deleted. This can't be undone."
        };

        ConfirmDialog.Open("Delete list?", message, "Delete list", () => DeleteListCore(list));
    }

    private void DeleteListCore(TodoList list)
    {
        if (_selectedTask is not null && ReferenceEquals(_selectedTask.OwnerList, list))
            CloseTaskDetails();

        var tasksToRemove = _allTaskItems.Where(i => ReferenceEquals(i.OwnerList, list)).ToList();
        foreach (var item in tasksToRemove)
        {
            _allTaskItems.Remove(item);
            _state.Tasks.Remove(item.Task);
            _taskItemsById.Remove(item.Task.Id);
        }

        var nav = ListItems.FirstOrDefault(n => ReferenceEquals(n.List, list));
        if (nav is not null)
            ListItems.Remove(nav);
        RefreshSidebarGroups();

        _lists.Remove(list);
        _state.Lists.Remove(list);
        StateStore.DeleteBackground(list.BackgroundImagePath);

        if (ReferenceEquals(_selectedList, list))
        {
            _selectedList = _lists.FirstOrDefault();
            _selectedSmart = _selectedList is null ? SmartListKind.MyDay : null;
        }

        Persist();
        RebuildView();
        ShowToast("List deleted");
    }

    // ----- Dialog handlers -----

    private void OnDateDialogPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(DatePickerDialogViewModel.IsOpen) && !DateDialog.IsOpen)
            _dialogTask = null;
    }

    private void OnDateDialogSave(DateTime? value)
    {
        var item = _dialogTask;
        var reminderMode = DateDialog.IsReminderMode;
        DateDialog.Close();
        _dialogTask = null;
        if (item is null)
            return;

        if (reminderMode)
            item.SetReminder(value);
        else
            item.SetDueDate(value);
    }

    private void OnRepeatDialogPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(RepeatDialogViewModel.IsOpen) && !RepeatDialog.IsOpen)
            _dialogTask = null;
    }

    private void OnRepeatDialogSave(string repeatKey)
    {
        var item = _dialogTask;
        RepeatDialog.Close();
        _dialogTask = null;
        item?.SetRepeat(repeatKey);
    }

    // ----- Data helpers -----

    private void BuildTaskItems()
    {
        foreach (var task in _state.Tasks)
        {
            task.Steps ??= new ObservableCollection<TodoStep>();
            task.Attachments ??= new ObservableCollection<TaskAttachment>();
            task.Title ??= string.Empty;
            task.Notes ??= string.Empty;
            task.RepeatKey ??= "none";
            var list = _lists.FirstOrDefault(l => l.Id == task.ListId) ?? GetDefaultList();
            task.ListId = list.Id;
            var item = CreateTaskItem(task, list);
            _allTaskItems.Add(item);
            _taskItemsById[task.Id] = item;
        }
    }

    private TaskItemViewModel CreateTaskItem(TodoTask task, TodoList list)
    {
        return new TaskItemViewModel(task, list, () => _isDark, OnTaskChanged, OnTaskDetailAction);
    }

    private void EnsureDefaultListId()
    {
        if (_lists.Count == 0)
        {
            var fallback = new TodoList { Name = "Tasks", ColorKey = "blue", IconKey = "home" };
            _lists.Add(fallback);
            _state.Lists.Add(fallback);
        }
    }

    private TodoList GetDefaultList()
    {
        return _lists[0];
    }

    private void Persist()
    {
        _state.LastOpenedDate = DateTime.Today.ToString("yyyy-MM-dd");
        StateStore.Save(_state);
        RecordStateFileStamp();
    }

    private void RecordStateFileStamp()
    {
        try
        {
            var info = new FileInfo(StateStore.DataFile);
            if (info.Exists)
            {
                _stateFileWriteTimeUtc = info.LastWriteTimeUtc;
                _stateFileLength = info.Length;
            }
            else
            {
                _stateFileWriteTimeUtc = DateTime.MinValue;
                _stateFileLength = -1;
            }
        }
        catch (IOException)
        {
            _stateFileWriteTimeUtc = DateTime.MinValue;
            _stateFileLength = -1;
        }
    }

    private bool HasStateFileChanged()
    {
        try
        {
            var info = new FileInfo(StateStore.DataFile);
            if (!info.Exists)
                return _stateFileWriteTimeUtc != DateTime.MinValue;
            return info.LastWriteTimeUtc != _stateFileWriteTimeUtc || info.Length != _stateFileLength;
        }
        catch (IOException)
        {
            return true;
        }
    }

    public void RefreshFromStore()
    {
        // Activation fires every time the window regains focus. Only reload and rebuild
        // when another process (for example the TUI or MCP server) actually changed the
        // database; otherwise rebuilding would make the whole window flicker.
        if (!HasStateFileChanged())
            return;

        var storedState = StateStore.Load();
        RecordStateFileStamp();
        var selectedListId = _selectedList?.Id;
        var selectedTaskId = _selectedTask?.Task.Id;

        SelectedTask = null;
        _state.ListGroups.Clear();
        _state.ListGroups.AddRange(storedState.ListGroups);
        _state.Lists.Clear();
        _state.Lists.AddRange(storedState.Lists);
        _state.Tasks.Clear();
        _state.Tasks.AddRange(storedState.Tasks);

        _lists.Clear();
        _lists.AddRange(_state.Lists);
        EnsureDefaultListId();
        ListItems.Clear();
        foreach (var list in _lists)
            ListItems.Add(new ListNavItemViewModel(list, SelectList, OpenEditList, DeleteList));
        RefreshSidebarGroups();

        _allTaskItems.Clear();
        _taskItemsById.Clear();
        BuildTaskItems();

        _selectedList = selectedListId is null
            ? null
            : _lists.FirstOrDefault(list => list.Id == selectedListId);
        if (_selectedList is null && _selectedSmart is null)
            _selectedSmart = FirstVisibleSmart() ?? SmartListKind.MyDay;

        if (selectedTaskId is not null && _taskItemsById.TryGetValue(selectedTaskId, out var selectedTask))
            SelectedTask = selectedTask;

        RebuildView();
    }

    // ----- View construction -----

    private void RebuildView()
    {
        var desiredGroups = new List<TaskGroupViewModel>();
        var desiredSuggestions = new List<TaskItemViewModel>();
        _myDayActiveCount = 0;

        if (!IsSearchActive && !IsSettingsView)
        {
            if (_selectedList is not null)
                BuildCustomListGroups(_selectedList, desiredGroups);
            else
            {
                switch (_selectedSmart ?? SmartListKind.MyDay)
                {
                    case SmartListKind.MyDay:
                        BuildMyDayGroups(desiredGroups);
                        break;
                    case SmartListKind.Important:
                        BuildImportantGroups(desiredGroups);
                        break;
                    case SmartListKind.Planned:
                        BuildPlannedGroups(desiredGroups);
                        break;
                    case SmartListKind.All:
                        BuildAllGroups(desiredGroups);
                        break;
                    case SmartListKind.Assigned:
                        break;
                }
            }
        }
        else if (IsSearchActive)
        {
            BuildSearchGroups(desiredGroups);
        }

        if (IsMyDayView)
            BuildSuggestions(desiredSuggestions);

        SyncGroups(desiredGroups);
        SyncSuggestions(desiredSuggestions);
        RefreshNavSelection();

        // Page header palette
        string? backgroundPath = null;
        if (_selectedList is not null)
            backgroundPath = _selectedList.BackgroundImagePath;
        else if (_selectedSmart is SmartListKind smartKind)
            backgroundPath = GetSmartAppearance(smartKind).BackgroundImagePath;

        ApplyPageBackground(backgroundPath);
        PageAccentBrush = BrushFactory.PageAccent(CurrentBaseHex, _isDark);
        PageIconBrush = PageAccentBrush;

        RaiseViewState();
    }

    private void SyncGroups(IReadOnlyList<TaskGroupViewModel> desired)
    {
        var existingByKey = new Dictionary<string, TaskGroupViewModel>(StringComparer.Ordinal);
        foreach (var group in Groups)
            existingByKey[group.Key] = group;

        var desiredKeys = new HashSet<string>(desired.Select(group => group.Key), StringComparer.Ordinal);
        for (var index = Groups.Count - 1; index >= 0; index--)
        {
            if (!desiredKeys.Contains(Groups[index].Key))
                Groups.RemoveAt(index);
        }

        for (var index = 0; index < desired.Count; index++)
        {
            var wanted = desired[index];
            if (existingByKey.TryGetValue(wanted.Key, out var existing))
            {
                existing.SyncFrom(wanted);
                var currentIndex = Groups.IndexOf(existing);
                if (currentIndex >= 0 && currentIndex != index)
                    Groups.Move(currentIndex, index);
            }
            else
            {
                Groups.Insert(Math.Min(index, Groups.Count), wanted);
                existingByKey[wanted.Key] = wanted;
            }
        }
    }

    private void SyncSuggestions(IReadOnlyList<TaskItemViewModel> desired)
    {
        var desiredSet = new HashSet<TaskItemViewModel>(desired);
        for (var index = Suggestions.Count - 1; index >= 0; index--)
        {
            if (!desiredSet.Contains(Suggestions[index]))
                Suggestions.RemoveAt(index);
        }

        for (var index = 0; index < desired.Count; index++)
        {
            var item = desired[index];
            var currentIndex = Suggestions.IndexOf(item);
            if (currentIndex < 0)
                Suggestions.Insert(index, item);
            else if (currentIndex != index)
                Suggestions.Move(currentIndex, index);
        }
    }

    private void ApplyPageBackground(string? backgroundPath)
    {
        if (string.IsNullOrEmpty(backgroundPath))
        {
            PageBackgroundBrush = BrushFactory.PageBackground(_isDark);
            return;
        }

        try
        {
            var info = new FileInfo(backgroundPath);
            var bitmapKey = $"{backgroundPath}|{info.Length}|{info.LastWriteTimeUtc.Ticks}";
            if (_backgroundBitmapKey != bitmapKey || _backgroundBitmap is null)
            {
                var previous = _backgroundBitmap;
                _backgroundBitmap = new Bitmap(backgroundPath);
                _backgroundBitmapKey = bitmapKey;
                if (previous is not null)
                    Dispatcher.UIThread.Post(previous.Dispose, DispatcherPriority.Background);
            }

            var brushKey = bitmapKey + "|" + (_isDark ? "dark" : "light");
            if (_backgroundBrushKey != brushKey || _backgroundBrush is null)
            {
                _backgroundBrush = new ImageBrush(_backgroundBitmap)
                {
                    Stretch = Stretch.UniformToFill,
                    Opacity = _isDark ? 0.18 : 0.24
                };
                _backgroundBrushKey = brushKey;
            }

            PageBackgroundBrush = _backgroundBrush;
        }
        catch
        {
            PageBackgroundBrush = BrushFactory.PageBackground(_isDark);
        }
    }

    private IEnumerable<TaskItemViewModel> ItemsForList(TodoList list) =>
        _allTaskItems.Where(i => ReferenceEquals(i.OwnerList, list));

    private static List<TaskItemViewModel> ActiveSorted(IEnumerable<TaskItemViewModel> items) =>
        items.Where(i => !i.IsCompleted)
            .OrderByDescending(i => i.Task.Priority)
            .ThenBy(i => i.Task.CreatedAt)
            .ThenBy(i => i.Task.Title, StringComparer.OrdinalIgnoreCase)
            .ToList();

    private static List<TaskItemViewModel> CompletedSorted(IEnumerable<TaskItemViewModel> items) =>
        items.Where(i => i.IsCompleted).OrderByDescending(i => i.Task.CompletedAt ?? i.Task.CreatedAt).ToList();

    private TaskGroupViewModel CreateCompletedGroup(List<TaskItemViewModel> completed, bool expanded, Action<TaskGroupViewModel> onToggled, bool showListName)
    {
        foreach (var item in completed)
            item.SetShowListName(showListName);

        var accent = BrushFactory.AccentColor(AccentService.GetAccentColor(_isDark).ToString(), _isDark);
        var group = new TaskGroupViewModel(
            "Completed",
            showHeader: true,
            isCompletedSection: true,
            isCollapsible: true,
            isExpanded: expanded,
            headerIconBackground: BrushFactory.WithAlpha(accent, 0x26),
            headerIconForeground: BrushFactory.Solid(accent),
            headerIcon: AppIcons.Get("check"),
            countText: completed.Count.ToString(),
            onToggled: onToggled,
            key: "completed");
        foreach (var item in completed)
            group.Tasks.Add(item);
        return group;
    }

    private static TaskGroupViewModel CreateActiveGroup()
    {
        return new TaskGroupViewModel("", showHeader: false, key: "active");
    }

    private void BuildCustomListGroups(TodoList list, List<TaskGroupViewModel> groups)
    {
        var items = ItemsForList(list).ToList();
        foreach (var item in items)
            item.SetShowListName(false);

        var active = ActiveSorted(items);
        if (active.Count > 0)
        {
            var group = CreateActiveGroup();
            foreach (var item in active)
                group.Tasks.Add(item);
            groups.Add(group);
        }

        var completed = CompletedSorted(items);
        if (completed.Count > 0)
        {
            groups.Add(CreateCompletedGroup(
                completed,
                _isOtherCompletedExpanded,
                g => _isOtherCompletedExpanded = g.IsExpanded,
                showListName: true));
        }
    }

    private void BuildImportantGroups(List<TaskGroupViewModel> groups)
    {
        var items = _allTaskItems.Where(i => i.Task.IsImportant).ToList();
        foreach (var item in items)
            item.SetShowListName(true);

        var active = ActiveSorted(items);
        if (active.Count > 0)
        {
            var group = CreateActiveGroup();
            foreach (var item in active)
                group.Tasks.Add(item);
            groups.Add(group);
        }

        var completed = CompletedSorted(items);
        if (completed.Count > 0)
        {
            groups.Add(CreateCompletedGroup(
                completed,
                _isOtherCompletedExpanded,
                g => _isOtherCompletedExpanded = g.IsExpanded,
                showListName: true));
        }
    }

    private void BuildMyDayGroups(List<TaskGroupViewModel> groups)
    {
        var items = _allTaskItems.Where(i => i.Task.IsMyDay).ToList();
        foreach (var item in items)
            item.SetShowListName(true);

        var active = ActiveSorted(items);
        _myDayActiveCount = active.Count;
        if (active.Count > 0)
        {
            var group = CreateActiveGroup();
            foreach (var item in active)
                group.Tasks.Add(item);
            groups.Add(group);
        }

        var completed = CompletedSorted(items);
        if (completed.Count > 0)
        {
            groups.Add(CreateCompletedGroup(
                completed,
                _isMyDayCompletedExpanded,
                g => _isMyDayCompletedExpanded = g.IsExpanded,
                showListName: true));
        }
    }

    private void BuildPlannedGroups(List<TaskGroupViewModel> groups)
    {
        var items = _allTaskItems.Where(i => i.Task.DueDate.HasValue || i.Task.Reminder.HasValue).ToList();
        foreach (var item in items)
            item.SetShowListName(true);

        var active = items.Where(i => !i.IsCompleted).ToList();
        var dateGroups = active
            .GroupBy(i => (i.Task.DueDate ?? i.Task.Reminder!.Value).Date)
            .OrderBy(g => g.Key)
            .ToList();

        foreach (var dateGroup in dateGroups)
        {
            var group = new TaskGroupViewModel(
                DisplayFormat.PlannedGroupHeader(dateGroup.Key),
                showHeader: true,
                isDateHeader: true,
                isCollapsible: false,
                isExpanded: true,
                key: "date:" + dateGroup.Key.ToString("yyyy-MM-dd"));
            foreach (var item in dateGroup.OrderBy(i => i.Task.CreatedAt).ThenBy(i => i.Task.Title, StringComparer.OrdinalIgnoreCase))
                group.Tasks.Add(item);
            groups.Add(group);
        }

        var completed = CompletedSorted(items);
        if (completed.Count > 0)
        {
            groups.Add(CreateCompletedGroup(
                completed,
                _isOtherCompletedExpanded,
                g => _isOtherCompletedExpanded = g.IsExpanded,
                showListName: true));
        }
    }

    private void BuildAllGroups(List<TaskGroupViewModel> groups)
    {
        var items = _allTaskItems.ToList();
        foreach (var item in items)
            item.SetShowListName(false);

        foreach (var list in _lists)
        {
            var active = ActiveSorted(ItemsForList(list));
            if (active.Count == 0)
                continue;

            var group = new TaskGroupViewModel(
                list.Name,
                showHeader: true,
                isListHeader: true,
                isCollapsible: false,
                isExpanded: true,
                headerIconBackground: BrushFactory.Solid(ListPalette.Hex(list.ColorKey)),
                headerIconForeground: Brushes.White,
                headerIcon: AppIcons.Get(list.IconKey),
                countText: null,
                key: "list:" + list.Id);
            foreach (var item in active)
                group.Tasks.Add(item);
            groups.Add(group);
        }

        var completed = CompletedSorted(items);
        if (completed.Count > 0)
        {
            groups.Add(CreateCompletedGroup(
                completed,
                _isOtherCompletedExpanded,
                g => _isOtherCompletedExpanded = g.IsExpanded,
                showListName: true));
        }
    }

    private static bool MatchesSearch(TaskItemViewModel item, string query)
    {
        if (item.Task.Title.Contains(query, StringComparison.OrdinalIgnoreCase))
            return true;
        if (item.Task.Notes.Contains(query, StringComparison.OrdinalIgnoreCase))
            return true;
        if (item.Task.Steps.Any(s => s.Title.Contains(query, StringComparison.OrdinalIgnoreCase)))
            return true;
        return item.ListName.Contains(query, StringComparison.OrdinalIgnoreCase);
    }

    private void BuildSearchGroups(List<TaskGroupViewModel> groups)
    {
        var query = _searchQuery.Trim();
        var matches = _allTaskItems.Where(i => MatchesSearch(i, query)).ToList();
        foreach (var item in matches)
            item.SetShowListName(false);

        foreach (var list in _lists)
        {
            var listMatches = matches.Where(i => ReferenceEquals(i.OwnerList, list)).ToList();
            if (listMatches.Count == 0)
                continue;

            var ordered = listMatches
                .OrderBy(i => i.IsCompleted ? 1 : 0)
                .ThenBy(i => i.IsCompleted ? -(i.Task.CompletedAt ?? i.Task.CreatedAt).Ticks : i.Task.CreatedAt.Ticks)
                .ToList();

            var group = new TaskGroupViewModel(
                list.Name,
                showHeader: true,
                isListHeader: true,
                isCollapsible: false,
                isExpanded: true,
                headerIconBackground: BrushFactory.Solid(ListPalette.Hex(list.ColorKey)),
                headerIconForeground: Brushes.White,
                headerIcon: AppIcons.Get(list.IconKey),
                countText: ordered.Count.ToString(),
                key: "search-list:" + list.Id);
            foreach (var item in ordered)
                group.Tasks.Add(item);
            groups.Add(group);
        }
    }

    private void BuildSuggestions(List<TaskItemViewModel> suggestions)
    {
        if (!_showSuggestions)
            return;

        var today = DateTime.Today;
        var candidates = _allTaskItems
            .Where(i => !i.IsCompleted && !i.Task.IsMyDay)
            .Select(i => new { Item = i, Score = SuggestionScore(i, today) })
            .OrderByDescending(x => x.Score)
            .ThenBy(x => x.Item.Task.DueDate ?? DateTime.MaxValue)
            .ThenBy(x => x.Item.Task.CreatedAt)
            .Take(5)
            .Select(x => x.Item)
            .ToList();

        foreach (var item in candidates)
        {
            item.SetShowListName(true);
            suggestions.Add(item);
        }
    }

    private static int SuggestionScore(TaskItemViewModel item, DateTime today)
    {
        var score = 0;
        if (item.Task.DueDate.HasValue)
        {
            var d = item.Task.DueDate.Value.Date;
            if (d <= today)
                score += 100;
            else if (d == today.AddDays(1))
                score += 60;
            else if (d <= today.AddDays(7))
                score += 30;
        }
        if (item.Task.Reminder.HasValue && item.Task.Reminder.Value.Date <= today)
            score += 25;
        if (item.Task.IsImportant)
            score += 40;
        if (item.Task.Steps.Count > 0)
            score += 5;
        return score;
    }

    private void RefreshNavSelection()
    {
        foreach (var nav in ListItems)
            nav.IsSelected = !IsSearchActive && !IsSettingsView && ReferenceEquals(_selectedList, nav.List);
        this.RaisePropertyChanged(nameof(IsMyDaySelected));
        this.RaisePropertyChanged(nameof(IsImportantSelected));
        this.RaisePropertyChanged(nameof(IsPlannedSelected));
        this.RaisePropertyChanged(nameof(IsAllSelected));
        this.RaisePropertyChanged(nameof(IsAssignedSelected));
        this.RaisePropertyChanged(nameof(IsSettingsSelected));
    }

    private void RaiseViewState()
    {
        foreach (var name in ViewPropertyNames)
            this.RaisePropertyChanged(name);
    }
}
