using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Linq;
using Avalonia.Media;
using ReactiveUI;
using Todoly.Models;
using Todoly.Services;

namespace Todoly.ViewModels;

public enum TaskDetailAction
{
    EditDueDate,
    EditReminder,
    EditRepeat
}

public enum TaskChangeKind
{
    General,
    Completed,
    Uncompleted,
    Important,
    MyDay,
    RepeatRescheduled,
    Deleted,
    CloseRequested,
    Moved
}

public sealed class TaskItemViewModel : ViewModelBase
{
    private readonly Action<TaskItemViewModel, TaskChangeKind> _onChanged;
    private readonly Action<TaskItemViewModel, TaskDetailAction>? _onDetailAction;
    private readonly Func<bool> _isDark;
    private bool _isSelected;
    private bool _showListName;
    private bool _isAddingStep;
    private bool _isNoteOpen;
    private bool _justCompleted;
    private string _newStepText = string.Empty;

    public TaskItemViewModel(
        TodoTask task,
        TodoList ownerList,
        Func<bool> isDark,
        Action<TaskItemViewModel, TaskChangeKind> onChanged,
        Action<TaskItemViewModel, TaskDetailAction>? onDetailAction = null)
    {
        Task = task;
        OwnerList = ownerList;
        _isDark = isDark;
        _onChanged = onChanged;
        _onDetailAction = onDetailAction;
        _isNoteOpen = !string.IsNullOrWhiteSpace(task.Notes);

        ToggleCompletedCommand = new RelayCommand(() => SetCompleted(!Task.IsCompleted));
        ToggleImportantCommand = new RelayCommand(ToggleImportant);
        ToggleMyDayCommand = new RelayCommand(ToggleMyDay);
        DeleteCommand = new RelayCommand(() => _onChanged(this, TaskChangeKind.Deleted));
        CloseCommand = new RelayCommand(() => _onChanged(this, TaskChangeKind.CloseRequested));
        ShowAddStepCommand = new RelayCommand(ShowAddStep);
        CancelAddStepCommand = new RelayCommand(() => IsAddingStep = false);
        AddStepCommand = new RelayCommand(AddStep);
        RemoveStepCommand = new RelayCommand<TodoStep>(RemoveStep);
        ToggleNoteCommand = new RelayCommand(ToggleNote);
        RemoveAttachmentCommand = new RelayCommand<TaskAttachment>(RemoveAttachment);
        EditDueDateCommand = new RelayCommand(() => _onDetailAction?.Invoke(this, TaskDetailAction.EditDueDate));
        EditReminderCommand = new RelayCommand(() => _onDetailAction?.Invoke(this, TaskDetailAction.EditReminder));
        EditRepeatCommand = new RelayCommand(() => _onDetailAction?.Invoke(this, TaskDetailAction.EditRepeat));

        Task.Steps.CollectionChanged += OnStepsCollectionChanged;
        foreach (var step in Task.Steps)
            AttachStep(step);
    }

    public TodoTask Task { get; }

    public TodoList OwnerList { get; private set; }

    public RelayCommand ToggleCompletedCommand { get; }
    public RelayCommand ToggleImportantCommand { get; }
    public RelayCommand ToggleMyDayCommand { get; }
    public RelayCommand DeleteCommand { get; }
    public RelayCommand CloseCommand { get; }
    public RelayCommand ShowAddStepCommand { get; }
    public RelayCommand CancelAddStepCommand { get; }
    public RelayCommand AddStepCommand { get; }
    public RelayCommand<TodoStep> RemoveStepCommand { get; }
    public RelayCommand ToggleNoteCommand { get; }
    public RelayCommand<TaskAttachment> RemoveAttachmentCommand { get; }
    public RelayCommand EditDueDateCommand { get; }
    public RelayCommand EditReminderCommand { get; }
    public RelayCommand EditRepeatCommand { get; }

    // ----- Basic task fields -----

    public string Title
    {
        get => Task.Title;
        set
        {
            var next = value ?? string.Empty;
            if (Task.Title == next)
                return;
            Task.Title = next;
            HandleLocalChange(TaskChangeKind.General);
        }
    }

    public string Notes
    {
        get => Task.Notes;
        set
        {
            var next = value ?? string.Empty;
            if (Task.Notes == next)
                return;
            Task.Notes = next;
            HandleLocalChange(TaskChangeKind.General);
        }
    }

    public bool IsCompleted
    {
        get => Task.IsCompleted;
        set
        {
            if (Task.IsCompleted == value)
                return;
            SetCompleted(value);
        }
    }

    public bool IsImportant
    {
        get => Task.IsImportant;
        set
        {
            if (Task.IsImportant == value)
                return;
            Task.IsImportant = value;
            HandleLocalChange(TaskChangeKind.Important);
        }
    }

    public string GroupName
    {
        get => Task.GroupName;
        set
        {
            var next = value?.Trim() ?? string.Empty;
            if (Task.GroupName == next)
                return;
            Task.GroupName = next;
            HandleLocalChange(TaskChangeKind.General);
        }
    }

    public TaskPriority Priority
    {
        get => Task.Priority;
        set
        {
            if (Task.Priority == value)
                return;
            Task.Priority = value;
            HandleLocalChange(TaskChangeKind.General);
        }
    }

    public bool IsMyDay
    {
        get => Task.IsMyDay;
        set
        {
            if (Task.IsMyDay == value)
                return;
            Task.IsMyDay = value;
            HandleLocalChange(TaskChangeKind.MyDay);
        }
    }

    public bool IsSelected
    {
        get => _isSelected;
        set => this.RaiseAndSetIfChanged(ref _isSelected, value);
    }

    /// <summary>
    /// True for a brief moment after a task is completed so the UI can play
    /// the completion animation (check pop, ripple, sparks and row flash).
    /// </summary>
    public bool JustCompleted
    {
        get => _justCompleted;
        private set => this.RaiseAndSetIfChanged(ref _justCompleted, value);
    }

    public bool ShowListName
    {
        get => _showListName;
        private set
        {
            if (_showListName == value)
                return;
            _showListName = value;
            this.RaisePropertyChanged(nameof(ShowListName));
            this.RaisePropertyChanged(nameof(HasMeta));
        }
    }

    public bool IsAddingStep
    {
        get => _isAddingStep;
        set => this.RaiseAndSetIfChanged(ref _isAddingStep, value);
    }

    public string NewStepText
    {
        get => _newStepText;
        set => this.RaiseAndSetIfChanged(ref _newStepText, value);
    }

    public bool IsNoteOpen
    {
        get => _isNoteOpen;
        set
        {
            if (_isNoteOpen == value)
                return;
            this.RaiseAndSetIfChanged(ref _isNoteOpen, value);
            this.RaisePropertyChanged(nameof(ShowAddNoteAction));
        }
    }

    // ----- Derived display properties -----

    public string ListName => OwnerList.Name;
    public string ListColorKey => OwnerList.ColorKey;
    public string ListColorHex => ListPalette.Hex(OwnerList.ColorKey);
    public Geometry ListIconGeometry => AppIcons.Get(OwnerList.IconKey);

    public IBrush ListAccentBrush => BrushFactory.Solid(BrushFactory.AccentColor(ListColorHex, _isDark()));
    public IBrush ListSolidBrush => BrushFactory.Solid(ListColorHex);
    public IBrush ListSoftBrush => BrushFactory.WithAlpha(BrushFactory.AccentColor(ListColorHex, _isDark()), 0x26);

    public bool IsOverdue => Task.DueDate.HasValue && !Task.IsCompleted && Task.DueDate.Value.Date < DateTime.Today;
    public bool HasDueDate => Task.DueDate.HasValue;
    public string DueDateText => DisplayFormat.DueDate(Task.DueDate);
    public string FullDueDateText => Task.DueDate.HasValue ? Task.DueDate.Value.ToString("dddd, MMMM d, yyyy") : string.Empty;

    public bool HasReminder => Task.Reminder.HasValue;
    public string ReminderText => DisplayFormat.Reminder(Task.Reminder);

    public bool HasRepeat => !string.IsNullOrEmpty(Task.RepeatKey) && Task.RepeatKey != "none";
    public string RepeatText => DisplayFormat.RepeatLabel(Task.RepeatKey);

    public bool HasSteps => Task.Steps.Count > 0;
    public int CompletedStepCount => Task.Steps.Count(s => s.IsCompleted);
    public int TotalStepCount => Task.Steps.Count;
    public string StepsProgressText => DisplayFormat.StepProgress(CompletedStepCount, TotalStepCount);

    public bool HasNotes => !string.IsNullOrWhiteSpace(Task.Notes);
    public bool HasAttachments => Task.Attachments.Count > 0;
    public string AttachmentsSummary => Task.Attachments.Count == 1 ? "1 attachment" : $"{Task.Attachments.Count} attachments";

    public bool HasMeta => HasDueDate || HasReminder || HasRepeat || HasSteps || HasNotes || HasAttachments || ShowListName || HasPriority || HasGroup;
    public bool HasGroup => !string.IsNullOrWhiteSpace(Task.GroupName);
    public bool HasPriority => Task.Priority != TaskPriority.None;
    public string PriorityText => Task.Priority == TaskPriority.None ? string.Empty : Task.Priority.ToString();
    public string GroupText => Task.GroupName;
    public static IReadOnlyList<TaskPriority> PriorityOptions { get; } =
        new[] { TaskPriority.None, TaskPriority.Low, TaskPriority.Medium, TaskPriority.High };

    // Action-row labels in the detail pane
    public string MyDayActionText => Task.IsMyDay ? "Added to My Day" : "Add to My Day";
    public string ReminderActionText => Task.Reminder.HasValue ? $"Remind me {ReminderText}" : "Remind me";
    public string DueDateActionText => DisplayFormat.DueDateAction(Task.DueDate);
    public string RepeatActionText => HasRepeat ? $"Repeat {DisplayFormat.RepeatName(Task.RepeatKey)}" : "Repeat";
    public bool ShowAddNoteAction => !IsNoteOpen;

    public string CreatedText
    {
        get
        {
            var created = Task.CreatedAt;
            if (created.Date == DateTime.Today)
                return $"Created today at {created:h:mm tt}";
            if (created.Year == DateTime.Today.Year)
                return $"Created {created:MMM d, yyyy}";
            return $"Created {created:MMM d, yyyy}";
        }
    }

    public string CompletedText => Task.CompletedAt.HasValue
        ? $"Completed {Task.CompletedAt.Value:MMM d, yyyy}"
        : string.Empty;

    public bool HasCompletedText => Task.CompletedAt.HasValue;

    // ----- Public operations used by MainViewModel / dialogs -----

    public void SetShowListName(bool value) => ShowListName = value;

    public void RefreshAll()
    {
        this.RaisePropertyChanged(string.Empty);
    }

    public void SetCompleted(bool value)
    {
        if (value && HasRepeat)
        {
            RescheduleRepeatingTask();
            JustCompleted = true;
            RefreshAll();
            _onChanged(this, TaskChangeKind.RepeatRescheduled);
            return;
        }

        Task.IsCompleted = value;
        Task.CompletedAt = value ? DateTime.Now : null;
        JustCompleted = value;
        RefreshAll();
        _onChanged(this, value ? TaskChangeKind.Completed : TaskChangeKind.Uncompleted);
    }

    public void EndCompletionCelebration() => JustCompleted = false;

    /// <summary>Restores completion without firing callbacks (used by Undo).</summary>
    public void ApplyCompletedStateSilently(bool value)
    {
        Task.IsCompleted = value;
        Task.CompletedAt = value ? DateTime.Now : null;
        JustCompleted = false;
        RefreshAll();
    }

    public void SetDueDate(DateTime? date, bool notify = true)
    {
        Task.DueDate = date?.Date;
        if (Task.DueDate == DateTime.Today)
            Task.IsMyDay = true;
        if (notify)
            HandleLocalChange(TaskChangeKind.General);
        else
            RefreshAll();
    }

    public void SetReminder(DateTime? reminder, bool notify = true)
    {
        Task.Reminder = reminder;
        if (notify)
            HandleLocalChange(TaskChangeKind.General);
        else
            RefreshAll();
    }

    public void SetRepeat(string repeatKey, bool notify = true)
    {
        Task.RepeatKey = string.IsNullOrWhiteSpace(repeatKey) ? "none" : repeatKey;
        if (notify)
            HandleLocalChange(TaskChangeKind.General);
        else
            RefreshAll();
    }

    public void MoveToList(TodoList newList, bool notify = true)
    {
        OwnerList = newList;
        Task.ListId = newList.Id;
        RefreshAll();
        if (notify)
            _onChanged(this, TaskChangeKind.Moved);
    }

    public void AddAttachments(IEnumerable<(string Name, string Size)> files)
    {
        var added = false;
        foreach (var file in files)
        {
            if (string.IsNullOrWhiteSpace(file.Name))
                continue;
            Task.Attachments.Add(new TaskAttachment { FileName = file.Name, SizeText = file.Size });
            added = true;
        }

        if (added)
            HandleLocalChange(TaskChangeKind.General);
    }

    // ----- Step editing -----

    private void ShowAddStep()
    {
        NewStepText = string.Empty;
        IsAddingStep = true;
    }

    private void AddStep()
    {
        var title = NewStepText.Trim();
        if (title.Length == 0)
            return;

        Task.Steps.Add(new TodoStep { Title = title });
        NewStepText = string.Empty;
        IsAddingStep = true;
    }

    private void RemoveStep(TodoStep? step)
    {
        if (step is not null)
            Task.Steps.Remove(step);
    }

    private void OnStepsCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (e.NewItems is not null)
        {
            foreach (TodoStep step in e.NewItems)
                AttachStep(step);
        }

        HandleLocalChange(TaskChangeKind.General);
    }

    private void AttachStep(TodoStep step)
    {
        step.PropertyChanged -= OnStepPropertyChanged;
        step.PropertyChanged += OnStepPropertyChanged;
    }

    private void OnStepPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        HandleLocalChange(TaskChangeKind.General);
    }

    // ----- Notes / attachments -----

    private void ToggleNote()
    {
        IsNoteOpen = !IsNoteOpen;
    }

    private void RemoveAttachment(TaskAttachment? attachment)
    {
        if (attachment is not null && Task.Attachments.Remove(attachment))
            HandleLocalChange(TaskChangeKind.General);
    }

    // ----- Internals -----

    private void ToggleImportant()
    {
        IsImportant = !IsImportant;
    }

    private void ToggleMyDay()
    {
        IsMyDay = !IsMyDay;
    }

    private void HandleLocalChange(TaskChangeKind kind)
    {
        RefreshAll();
        _onChanged(this, kind);
    }

    private void RescheduleRepeatingTask()
    {
        var today = DateTime.Today;
        var baseDate = Task.DueDate?.Date ?? today;
        var originalReminder = Task.Reminder;
        DateTime next;

        switch (Task.RepeatKey)
        {
            case "daily":
                next = baseDate.AddDays(1);
                while (next < today)
                    next = next.AddDays(1);
                break;
            case "weekdays":
                next = baseDate.AddDays(1);
                while (next < today || next.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday)
                    next = next.AddDays(1);
                break;
            case "weekly":
                next = baseDate.AddDays(7);
                while (next < today)
                    next = next.AddDays(7);
                break;
            case "monthly":
                next = baseDate.AddMonths(1);
                var guard = 0;
                while (next < today && guard++ < 240)
                    next = next.AddMonths(1);
                break;
            case "yearly":
                next = baseDate.AddYears(1);
                var yearGuard = 0;
                while (next < today && yearGuard++ < 50)
                    next = next.AddYears(1);
                break;
            default:
                next = baseDate.AddDays(1);
                break;
        }

        Task.DueDate = next;
        if (originalReminder.HasValue)
        {
            var timeOfDay = originalReminder.Value.TimeOfDay;
            var newReminder = next.Add(timeOfDay);
            if (newReminder <= DateTime.Now)
                newReminder = DateTime.Now.AddHours(1);
            Task.Reminder = newReminder;
        }
    }
}
