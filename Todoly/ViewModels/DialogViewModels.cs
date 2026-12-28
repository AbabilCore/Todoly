using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using ReactiveUI;
using Todoly.Models;
using Todoly.Services;

namespace Todoly.ViewModels;

public interface IDialogViewModel
{
    bool IsOpen { get; set; }
    void Close();
}

public sealed record ListDraft(string Name, string IconKey, string ColorKey, string BackgroundImagePath, string GroupId);
public sealed record ListGroupOption(string Id, string Name);

public sealed class ListEditorDialogViewModel : ViewModelBase, IDialogViewModel
{
    private readonly Action<ListDraft> _onSave;
    private bool _isOpen;
    private bool _isEditMode;
    private string _name = string.Empty;
    private string _errorText = string.Empty;
    private string _backgroundImagePath = string.Empty;
    private string _backgroundListId = string.Empty;
    private IImage? _previewBackgroundImage;
    private ListIconOptionViewModel? _selectedIcon;
    private ListGroupOption? _selectedGroupOption;

    public ListEditorDialogViewModel(Action<ListDraft> onSave)
    {
        _onSave = onSave;
        ColorPicker = new ColorSelectionViewModel();

        foreach (var icon in ListPalette.Icons)
            Icons.Add(new ListIconOptionViewModel(icon.Key, icon.Label, SelectIcon));

        SaveCommand = new RelayCommand(Save);
        CancelCommand = new RelayCommand(Close);
        RemoveBackgroundCommand = new RelayCommand(RemoveBackground);
        SelectIcon(_selectedIcon = Icons[0]);
        ColorPicker.SetColor("blue");
    }

    public ObservableCollection<ListIconOptionViewModel> Icons { get; } = new();
    public ObservableCollection<ListGroupOption> GroupOptions { get; } = new();
    public ColorSelectionViewModel ColorPicker { get; }
    public RelayCommand SaveCommand { get; }
    public RelayCommand CancelCommand { get; }
    public RelayCommand RemoveBackgroundCommand { get; }

    public bool IsOpen
    {
        get => _isOpen;
        set => this.RaiseAndSetIfChanged(ref _isOpen, value);
    }

    public bool IsEditMode
    {
        get => _isEditMode;
        set
        {
            this.RaiseAndSetIfChanged(ref _isEditMode, value);
            this.RaisePropertyChanged(nameof(DialogTitle));
            this.RaisePropertyChanged(nameof(PrimaryButtonText));
        }
    }

    public string DialogTitle => IsEditMode ? "Edit list" : "Create a list";
    public string PrimaryButtonText => IsEditMode ? "Save" : "Create";

    public ListGroupOption? SelectedGroupOption
    {
        get => _selectedGroupOption;
        set => this.RaiseAndSetIfChanged(ref _selectedGroupOption, value);
    }

    public string Name
    {
        get => _name;
        set
        {
            this.RaiseAndSetIfChanged(ref _name, value);
            this.RaisePropertyChanged(nameof(PreviewName));
            if (!string.IsNullOrEmpty(ErrorText) && !string.IsNullOrWhiteSpace(value))
                ErrorText = string.Empty;
        }
    }

    public string ErrorText
    {
        get => _errorText;
        set
        {
            this.RaiseAndSetIfChanged(ref _errorText, value);
            this.RaisePropertyChanged(nameof(HasError));
        }
    }

    public bool HasError => !string.IsNullOrEmpty(ErrorText);
    public string PreviewName => string.IsNullOrWhiteSpace(Name) ? "List name" : Name.Trim();
    public IBrush PreviewColorBrush => ColorPicker.PreviewColorBrush;
    public Geometry PreviewIconGeometry => _selectedIcon?.IconGeometry ?? AppIcons.Get("home");
    public IImage? PreviewBackgroundImage => _previewBackgroundImage;
    public bool HasBackgroundImage => _previewBackgroundImage is not null;
    public string BackgroundImageText => HasBackgroundImage ? "Background picture added" : "No background picture";

    public void OpenCreate(IEnumerable<TodoListGroup> groups, string groupId = "")
    {
        IsEditMode = false;
        SetGroupOptions(groups, groupId);
        Name = string.Empty;
        ErrorText = string.Empty;
        _backgroundListId = Guid.NewGuid().ToString("N");
        SetBackground(string.Empty);
        SelectIcon(Icons[0]);
        ColorPicker.SetColor("blue");
        IsOpen = true;
    }

    public void OpenEdit(TodoList list, IEnumerable<TodoListGroup> groups)
    {
        IsEditMode = true;
        SetGroupOptions(groups, list.GroupId);
        Name = list.Name;
        ErrorText = string.Empty;
        _backgroundListId = list.Id;
        SetBackground(list.BackgroundImagePath);
        var icon = Icons.FirstOrDefault(i => i.Key.Equals(list.IconKey, StringComparison.OrdinalIgnoreCase)) ?? Icons[0];
        SelectIcon(icon);
        ColorPicker.SetColor(list.ColorKey);
        IsOpen = true;
    }

    public void Close()
    {
        IsOpen = false;
        ErrorText = string.Empty;
    }

    private void SetGroupOptions(IEnumerable<TodoListGroup> groups, string selectedGroupId)
    {
        GroupOptions.Clear();
        GroupOptions.Add(new ListGroupOption(string.Empty, "No group"));
        foreach (var group in groups)
            GroupOptions.Add(new ListGroupOption(group.Id, group.Name));
        SelectedGroupOption = GroupOptions.FirstOrDefault(option => option.Id == selectedGroupId) ?? GroupOptions[0];
    }

    private void SelectIcon(ListIconOptionViewModel icon)
    {
        _selectedIcon = icon;
        foreach (var option in Icons)
            option.IsSelected = ReferenceEquals(option, icon);
        this.RaisePropertyChanged(nameof(PreviewIconGeometry));
    }

    private void Save()
    {
        var name = Name.Trim();
        if (name.Length == 0)
        {
            ErrorText = "Give your list a name.";
            return;
        }

        if (name.Length > 60)
            name = name[..60];
        if (ColorPicker.HasColorError)
            return;

        _onSave(new ListDraft(name, _selectedIcon?.Key ?? "home", ColorPicker.SelectedColorKey,
            _backgroundImagePath, SelectedGroupOption?.Id ?? string.Empty));
    }

    public async Task SetBackgroundFromStreamAsync(string fileName, System.IO.Stream stream)
    {
        var savedPath = await StateStore.SaveBackgroundAsync(_backgroundListId, fileName, stream);
        if (!string.IsNullOrEmpty(savedPath))
            SetBackground(savedPath);
    }

    public void RemoveBackground()
    {
        StateStore.DeleteBackground(_backgroundImagePath);
        SetBackground(string.Empty);
    }

    private void SetBackground(string path)
    {
        _backgroundImagePath = path;
        _previewBackgroundImage = null;
        if (!string.IsNullOrEmpty(path))
        {
            try
            {
                _previewBackgroundImage = new Bitmap(path);
            }
            catch
            {
                _backgroundImagePath = string.Empty;
            }
        }

        this.RaisePropertyChanged(nameof(PreviewBackgroundImage));
        this.RaisePropertyChanged(nameof(HasBackgroundImage));
        this.RaisePropertyChanged(nameof(BackgroundImageText));
    }
}

public sealed record SmartListAppearanceDraft(string ColorKey, string BackgroundImagePath);

public sealed class SmartListAppearanceDialogViewModel : ViewModelBase, IDialogViewModel
{
    private readonly Action<SmartListAppearanceDraft> _onSave;
    private bool _isOpen;
    private string _title = string.Empty;
    private string _appearanceId = string.Empty;
    private string _backgroundImagePath = string.Empty;
    private IImage? _previewBackgroundImage;

    public SmartListAppearanceDialogViewModel(Action<SmartListAppearanceDraft> onSave)
    {
        _onSave = onSave;
        ColorPicker = new ColorSelectionViewModel();

        SaveCommand = new RelayCommand(Save);
        CancelCommand = new RelayCommand(Close);
        RemoveBackgroundCommand = new RelayCommand(RemoveBackground);
    }

    public ColorSelectionViewModel ColorPicker { get; }
    public RelayCommand SaveCommand { get; }
    public RelayCommand CancelCommand { get; }
    public RelayCommand RemoveBackgroundCommand { get; }
    public string Title => _title;
    public IBrush PreviewColorBrush => ColorPicker.PreviewColorBrush;
    public IImage? PreviewBackgroundImage => _previewBackgroundImage;
    public bool HasBackgroundImage => _previewBackgroundImage is not null;
    public string BackgroundImageText => HasBackgroundImage ? "Background picture added" : "No background picture";

    public bool IsOpen
    {
        get => _isOpen;
        set => this.RaiseAndSetIfChanged(ref _isOpen, value);
    }

    public void Open(string title, string appearanceId, SmartListAppearance appearance)
    {
        _title = "Edit " + title;
        _appearanceId = appearanceId;
        this.RaisePropertyChanged(nameof(Title));

        ColorPicker.SetColor(string.IsNullOrEmpty(appearance.ColorKey) ? "blue" : appearance.ColorKey);
        SetBackground(appearance.BackgroundImagePath);
        IsOpen = true;
    }

    public void Close()
    {
        IsOpen = false;
    }

    public async Task SetBackgroundFromStreamAsync(string fileName, System.IO.Stream stream)
    {
        var savedPath = await StateStore.SaveBackgroundAsync("smart-" + _appearanceId, fileName, stream);
        if (!string.IsNullOrEmpty(savedPath))
            SetBackground(savedPath);
    }

    public void RemoveBackground()
    {
        StateStore.DeleteBackground(_backgroundImagePath);
        SetBackground(string.Empty);
    }

    private void SetBackground(string path)
    {
        _backgroundImagePath = path;
        _previewBackgroundImage = null;
        if (!string.IsNullOrEmpty(path))
        {
            try
            {
                _previewBackgroundImage = new Bitmap(path);
            }
            catch
            {
                _backgroundImagePath = string.Empty;
            }
        }

        this.RaisePropertyChanged(nameof(PreviewBackgroundImage));
        this.RaisePropertyChanged(nameof(HasBackgroundImage));
        this.RaisePropertyChanged(nameof(BackgroundImageText));
    }

    private void Save()
    {
        if (ColorPicker.HasColorError)
            return;
        _onSave(new SmartListAppearanceDraft(ColorPicker.SelectedColorKey, _backgroundImagePath));
    }
}

public sealed class DatePickerDialogViewModel : ViewModelBase, IDialogViewModel
{
    private readonly Action<DateTime?> _onSave;
    private bool _isOpen;
    private bool _isReminderMode;
    private DateTime? _selectedDate;
    private TimeSpan _selectedTime;
    private string _sourceTitle = string.Empty;

    public DatePickerDialogViewModel(Action<DateTime?> onSave)
    {
        _onSave = onSave;
        SaveCommand = new RelayCommand(Save);
        RemoveCommand = new RelayCommand(Remove);
        CancelCommand = new RelayCommand(Close);
        SetTodayCommand = new RelayCommand(() => SetDate(DateTime.Today));
        SetTomorrowCommand = new RelayCommand(() => SetDate(DateTime.Today.AddDays(1)));
        SetNextWeekCommand = new RelayCommand(() => SetDate(DateTime.Today.AddDays(7)));
        SetLaterTodayCommand = new RelayCommand(SetLaterToday);
    }

    public RelayCommand SaveCommand { get; }
    public RelayCommand RemoveCommand { get; }
    public RelayCommand CancelCommand { get; }
    public RelayCommand SetTodayCommand { get; }
    public RelayCommand SetTomorrowCommand { get; }
    public RelayCommand SetNextWeekCommand { get; }
    public RelayCommand SetLaterTodayCommand { get; }

    public bool IsOpen
    {
        get => _isOpen;
        set => this.RaiseAndSetIfChanged(ref _isOpen, value);
    }

    public bool IsReminderMode
    {
        get => _isReminderMode;
        set
        {
            this.RaiseAndSetIfChanged(ref _isReminderMode, value);
            this.RaisePropertyChanged(nameof(DialogTitle));
            this.RaisePropertyChanged(nameof(RemoveButtonText));
            this.RaisePropertyChanged(nameof(SaveButtonText));
            this.RaisePropertyChanged(nameof(TaskSummary));
        }
    }

    public string TaskTitle { get; private set; } = string.Empty;
    public string DialogTitle => IsReminderMode ? "Remind me" : "Due date";
    public string RemoveButtonText => IsReminderMode ? "Remove reminder" : "Remove due date";
    public string SaveButtonText => IsReminderMode ? "Set reminder" : "Save";
    public string TaskSummary => string.IsNullOrWhiteSpace(TaskTitle) ? string.Empty : TaskTitle;
    public bool HasTaskTitle => !string.IsNullOrWhiteSpace(TaskTitle);

    public DateTime? SelectedDate
    {
        get => _selectedDate;
        set
        {
            this.RaiseAndSetIfChanged(ref _selectedDate, value?.Date);
            this.RaisePropertyChanged(nameof(SelectedDateOffset));
            this.RaisePropertyChanged(nameof(HasSelectedDate));
            this.RaisePropertyChanged(nameof(SelectionSummary));
        }
    }

    public DateTimeOffset? SelectedDateOffset
    {
        get => _selectedDate.HasValue ? new DateTimeOffset(_selectedDate.Value.Date) : null;
        set => SelectedDate = value?.Date;
    }

    public TimeSpan? SelectedTime
    {
        get => _selectedTime;
        set
        {
            var next = value ?? new TimeSpan(9, 0, 0);
            if (_selectedTime == next)
                return;
            _selectedTime = next;
            this.RaisePropertyChanged(nameof(SelectedTime));
            this.RaisePropertyChanged(nameof(SelectionSummary));
        }
    }

    public bool HasSelectedDate => _selectedDate.HasValue;

    public string SelectionSummary
    {
        get
        {
            if (!_selectedDate.HasValue)
                return IsReminderMode ? "Choose a date and time" : "No date selected";
            var d = _selectedDate.Value.Date;
            var label = DisplayFormat.DueDate(d);
            return IsReminderMode ? $"{label} at {FormatTime(_selectedTime)}" : $"{label} · {d:dddd, MMMM d, yyyy}";
        }
    }

    public bool CanAssignTime => IsReminderMode && _selectedDate.HasValue;

    public void OpenForDueDate(TodoTask task)
    {
        IsReminderMode = false;
        TaskTitle = task.Title;
        this.RaisePropertyChanged(nameof(TaskTitle));
        this.RaisePropertyChanged(nameof(TaskSummary));
        this.RaisePropertyChanged(nameof(HasTaskTitle));
        _selectedDate = task.DueDate?.Date;
        _selectedTime = new TimeSpan(9, 0, 0);
        RaiseDateProperties();
        IsOpen = true;
    }

    public void OpenForReminder(TodoTask task)
    {
        IsReminderMode = true;
        TaskTitle = task.Title;
        this.RaisePropertyChanged(nameof(TaskTitle));
        this.RaisePropertyChanged(nameof(TaskSummary));
        this.RaisePropertyChanged(nameof(HasTaskTitle));

        var initial = task.Reminder ?? DateTime.Now.AddHours(1);
        if (task.Reminder is null && task.DueDate.HasValue)
            initial = task.DueDate.Value.Date.AddHours(9);
        _selectedDate = initial.Date;
        _selectedTime = new TimeSpan(initial.Hour, initial.Minute, 0);
        RaiseDateProperties();
        IsOpen = true;
    }

    public void Close() => IsOpen = false;

    private void RaiseDateProperties()
    {
        this.RaisePropertyChanged(nameof(SelectedDate));
        this.RaisePropertyChanged(nameof(SelectedDateOffset));
        this.RaisePropertyChanged(nameof(SelectedTime));
        this.RaisePropertyChanged(nameof(HasSelectedDate));
        this.RaisePropertyChanged(nameof(SelectionSummary));
        this.RaisePropertyChanged(nameof(CanAssignTime));
    }

    private void SetDate(DateTime date)
    {
        SelectedDate = date;
        if (IsReminderMode && _selectedTime == default)
            SelectedTime = new TimeSpan(9, 0, 0);
    }

    private void SetLaterToday()
    {
        var later = DateTime.Now.AddHours(2);
        later = new DateTime(later.Year, later.Month, later.Day, later.Hour, 0, 0);
        _selectedDate = later.Date;
        _selectedTime = later.TimeOfDay;
        RaiseDateProperties();
    }

    private void Save()
    {
        if (!_selectedDate.HasValue)
        {
            if (IsReminderMode)
            {
                // Default to today when a reminder is requested without a date.
                _selectedDate = DateTime.Today;
            }
            else
            {
                _onSave(null);
                return;
            }
        }

        var date = _selectedDate.Value.Date;
        if (IsReminderMode)
        {
            var combined = date.Add(_selectedTime);
            if (combined <= DateTime.Now && date == DateTime.Today)
                combined = DateTime.Now.AddMinutes(5);
            _onSave(combined);
        }
        else
        {
            _onSave(date);
        }
    }

    private void Remove() => _onSave(null);

    private static string FormatTime(TimeSpan time)
    {
        var dt = DateTime.Today.Add(time);
        return dt.ToString("h:mm tt");
    }
}

public sealed class RepeatDialogViewModel : ViewModelBase, IDialogViewModel
{
    private readonly Action<string> _onSave;
    private bool _isOpen;
    private string _selectedKey = "none";
    private string _taskTitle = string.Empty;

    public RepeatDialogViewModel(Action<string> onSave)
    {
        _onSave = onSave;
        Options = new ObservableCollection<RepeatOptionViewModel>
        {
            new("none", "Does not repeat", "Keep this a one-time task", SelectOption),
            new("daily", "Every day", "Repeat on the same time every day", SelectOption),
            new("weekdays", "Every weekday", "Repeat Monday through Friday", SelectOption),
            new("weekly", "Every week", "Repeat on the same day each week", SelectOption),
            new("monthly", "Every month", "Repeat on the same date each month", SelectOption),
            new("yearly", "Every year", "Repeat on the same date each year", SelectOption)
        };
        SelectOption(Options[0]);
        SaveCommand = new RelayCommand(Save);
        CancelCommand = new RelayCommand(Close);
    }

    public ObservableCollection<RepeatOptionViewModel> Options { get; }
    public RelayCommand SaveCommand { get; }
    public RelayCommand CancelCommand { get; }

    public bool IsOpen
    {
        get => _isOpen;
        set => this.RaiseAndSetIfChanged(ref _isOpen, value);
    }

    public string TaskTitle
    {
        get => _taskTitle;
        private set
        {
            this.RaiseAndSetIfChanged(ref _taskTitle, value);
            this.RaisePropertyChanged(nameof(HasTaskTitle));
        }
    }

    public bool HasTaskTitle => !string.IsNullOrWhiteSpace(TaskTitle);

    public void Open(string currentKey, string taskTitle)
    {
        TaskTitle = taskTitle;
        var option = Options.FirstOrDefault(o => o.Key == currentKey) ?? Options[0];
        SelectOption(option);
        IsOpen = true;
    }

    public void Close() => IsOpen = false;

    private void SelectOption(RepeatOptionViewModel option)
    {
        _selectedKey = option.Key;
        foreach (var item in Options)
            item.IsSelected = ReferenceEquals(item, option);
    }

    private void Save() => _onSave(_selectedKey);
}

public sealed class ConfirmDialogViewModel : ViewModelBase, IDialogViewModel
{
    private bool _isOpen;
    private string _title = string.Empty;
    private string _message = string.Empty;
    private string _confirmText = "Delete";
    private string _cancelText = "Cancel";
    private bool _isDanger = true;
    private Action? _onConfirm;

    public ConfirmDialogViewModel()
    {
        ConfirmCommand = new RelayCommand(Confirm);
        CancelCommand = new RelayCommand(Close);
    }

    public RelayCommand ConfirmCommand { get; }
    public RelayCommand CancelCommand { get; }

    public bool IsOpen
    {
        get => _isOpen;
        set => this.RaiseAndSetIfChanged(ref _isOpen, value);
    }

    public string Title
    {
        get => _title;
        private set => this.RaiseAndSetIfChanged(ref _title, value);
    }

    public string Message
    {
        get => _message;
        private set => this.RaiseAndSetIfChanged(ref _message, value);
    }

    public string ConfirmText
    {
        get => _confirmText;
        private set => this.RaiseAndSetIfChanged(ref _confirmText, value);
    }

    public string CancelText
    {
        get => _cancelText;
        private set => this.RaiseAndSetIfChanged(ref _cancelText, value);
    }

    public bool IsDanger
    {
        get => _isDanger;
        private set => this.RaiseAndSetIfChanged(ref _isDanger, value);
    }

    public void Open(string title, string message, string confirmText, Action onConfirm, bool isDanger = true, string cancelText = "Cancel")
    {
        Title = title;
        Message = message;
        ConfirmText = confirmText;
        CancelText = cancelText;
        IsDanger = isDanger;
        _onConfirm = onConfirm;
        IsOpen = true;
    }

    public void Close()
    {
        IsOpen = false;
        _onConfirm = null;
    }

    private void Confirm()
    {
        var action = _onConfirm;
        Close();
        action?.Invoke();
    }
}

public sealed class AboutDialogViewModel : ViewModelBase, IDialogViewModel
{
    private bool _isOpen;

    public AboutDialogViewModel()
    {
        CloseCommand = new RelayCommand(Close);
    }

    public RelayCommand CloseCommand { get; }

    public bool IsOpen
    {
        get => _isOpen;
        set => this.RaiseAndSetIfChanged(ref _isOpen, value);
    }

    public void Close() => IsOpen = false;
}
