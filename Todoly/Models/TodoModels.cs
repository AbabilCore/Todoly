using System;
using System.Collections.ObjectModel;
using ReactiveUI;

namespace Todoly.Models;

public sealed class TodoList : ReactiveObject
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = string.Empty;
    public string ColorKey { get; set; } = "blue";
    public string IconKey { get; set; } = "home";
    public string BackgroundImagePath { get; set; } = string.Empty;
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

public sealed class TodoTask : ReactiveObject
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
        set => this.RaiseAndSetIfChanged(ref _title, value);
    }

    public string Notes
    {
        get => _notes;
        set => this.RaiseAndSetIfChanged(ref _notes, value);
    }

    public bool IsCompleted
    {
        get => _isCompleted;
        set => this.RaiseAndSetIfChanged(ref _isCompleted, value);
    }

    public bool IsImportant
    {
        get => _isImportant;
        set => this.RaiseAndSetIfChanged(ref _isImportant, value);
    }

    public bool IsMyDay
    {
        get => _isMyDay;
        set => this.RaiseAndSetIfChanged(ref _isMyDay, value);
    }

    public DateTime? DueDate
    {
        get => _dueDate;
        set => this.RaiseAndSetIfChanged(ref _dueDate, value);
    }

    public DateTime? Reminder
    {
        get => _reminder;
        set => this.RaiseAndSetIfChanged(ref _reminder, value);
    }

    public DateTime? CompletedAt
    {
        get => _completedAt;
        set => this.RaiseAndSetIfChanged(ref _completedAt, value);
    }

    public DateTime CreatedAt { get; set; } = DateTime.Now;
    public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;

    /// <summary>none, daily, weekdays, weekly, monthly, yearly</summary>
    public string RepeatKey { get; set; } = "none";

    public ObservableCollection<TodoStep> Steps { get; set; } = new();
    public ObservableCollection<TaskAttachment> Attachments { get; set; } = new();
}

public sealed class TodoStep : ReactiveObject
{
    private string _title = string.Empty;
    private bool _isCompleted;

    public string Id { get; set; } = Guid.NewGuid().ToString("N");

    public string Title
    {
        get => _title;
        set => this.RaiseAndSetIfChanged(ref _title, value);
    }

    public bool IsCompleted
    {
        get => _isCompleted;
        set => this.RaiseAndSetIfChanged(ref _isCompleted, value);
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
