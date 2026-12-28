using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace Todoly.Models;

public abstract class ObservableModel : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    protected bool SetProperty<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
            return false;

        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        return true;
    }
}

public sealed class TodoList : ObservableModel
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = string.Empty;
    public string GroupId { get; set; } = string.Empty;
    public int SortOrder { get; set; }
    public string ColorKey { get; set; } = "blue";
    public string IconKey { get; set; } = "home";
    public string BackgroundImagePath { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; } = DateTime.Now;
    public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;
}

public sealed class TodoListGroup
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = string.Empty;
    public int SortOrder { get; set; }
    public bool IsCollapsed { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.Now;
    public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;
}

public enum TaskPriority
{
    None,
    Low,
    Medium,
    High
}

public sealed class TodoTask : ObservableModel
{
    private string _title = string.Empty;
    private string _notes = string.Empty;
    private bool _isCompleted;
    private bool _isImportant;
    private bool _isMyDay;
    private DateTime? _dueDate;
    private DateTime? _reminder;
    private DateTime? _completedAt;

    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string ListId { get; set; } = string.Empty;
    public string GroupName { get; set; } = string.Empty;
    public TaskPriority Priority { get; set; } = TaskPriority.None;

    public string Title
    {
        get => _title;
        set => SetProperty(ref _title, value);
    }

    public string Notes
    {
        get => _notes;
        set => SetProperty(ref _notes, value);
    }

    public bool IsCompleted
    {
        get => _isCompleted;
        set => SetProperty(ref _isCompleted, value);
    }

    public bool IsImportant
    {
        get => _isImportant;
        set => SetProperty(ref _isImportant, value);
    }

    public bool IsMyDay
    {
        get => _isMyDay;
        set => SetProperty(ref _isMyDay, value);
    }

    public DateTime? DueDate
    {
        get => _dueDate;
        set => SetProperty(ref _dueDate, value);
    }

    public DateTime? Reminder
    {
        get => _reminder;
        set => SetProperty(ref _reminder, value);
    }

    public DateTime? CompletedAt
    {
        get => _completedAt;
        set => SetProperty(ref _completedAt, value);
    }

    public DateTime CreatedAt { get; set; } = DateTime.Now;
    public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;

    /// <summary>none, daily, weekdays, weekly, monthly, yearly</summary>
    public string RepeatKey { get; set; } = "none";

    public ObservableCollection<TodoStep> Steps { get; set; } = new();
    public ObservableCollection<TaskAttachment> Attachments { get; set; } = new();
}

public sealed class TodoStep : ObservableModel
{
    private string _title = string.Empty;
    private bool _isCompleted;

    public string Id { get; set; } = Guid.NewGuid().ToString("N");

    public string Title
    {
        get => _title;
        set => SetProperty(ref _title, value);
    }

    public bool IsCompleted
    {
        get => _isCompleted;
        set => SetProperty(ref _isCompleted, value);
    }
}

public sealed class TaskAttachment
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string FileName { get; set; } = string.Empty;
    public string SizeText { get; set; } = string.Empty;
}

public sealed class SmartListAppearance
{
    public string ColorKey { get; set; } = string.Empty;
    public string BackgroundImagePath { get; set; } = string.Empty;
}

public enum SmartListKind
{
    MyDay,
    Important,
    Planned,
    All,
    Assigned
}
