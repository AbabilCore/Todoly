using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Todoly.Models;

namespace Todoly.Services;

public sealed record TodoListInfo(string Id, string Name, string ColorKey, int TaskCount);

public sealed record TodoTaskInfo(
    string Id,
    string Title,
    string ListId,
    string ListName,
    string Notes,
    bool IsCompleted,
    bool IsImportant,
    bool IsMyDay,
    string? DueDate,
    string? Reminder,
    string Priority,
    string GroupName,
    string RepeatKey,
    DateTime CreatedAt,
    IReadOnlyList<TodoStepInfo> Steps);

public sealed record TodoStepInfo(string Id, string Title, bool IsCompleted);

public sealed class TodoCommandService
{
    private static readonly object StateLock = new();

    public IReadOnlyList<TodoListInfo> GetLists()
    {
        lock (StateLock)
        {
            var state = StateStore.Load();
            return state.Lists
                .Select(list => new TodoListInfo(list.Id, list.Name, list.ColorKey,
                    state.Tasks.Count(task => task.ListId == list.Id)))
                .ToList();
        }
    }

    public IReadOnlyList<TodoTaskInfo> GetTasks(string? listIdOrName = null, string? search = null, bool includeCompleted = false)
    {
        lock (StateLock)
        {
            var state = StateStore.Load();
            var list = string.IsNullOrWhiteSpace(listIdOrName) ? null : ResolveList(state, listIdOrName);
            var tasks = state.Tasks.AsEnumerable();
            if (list is not null)
                tasks = tasks.Where(task => task.ListId == list.Id);
            if (!includeCompleted)
                tasks = tasks.Where(task => !task.IsCompleted);
            if (!string.IsNullOrWhiteSpace(search))
                tasks = tasks.Where(task => task.Title.Contains(search, StringComparison.OrdinalIgnoreCase) ||
                                            task.Notes.Contains(search, StringComparison.OrdinalIgnoreCase));

            var listsById = state.Lists.ToDictionary(item => item.Id, StringComparer.Ordinal);
            return tasks.OrderByDescending(task => task.Priority)
                .ThenBy(task => task.CreatedAt)
                .Select(task => ToTaskInfo(task, listsById.GetValueOrDefault(task.ListId)))
                .ToList();
        }
    }

    public TodoTaskInfo AddTask(
        string title,
        string? listIdOrName = null,
        string? notes = null,
        string? dueDate = null,
        bool isImportant = false,
        bool isMyDay = false,
        string priority = "none")
    {
        var normalizedTitle = title?.Trim();
        if (string.IsNullOrEmpty(normalizedTitle))
            throw new ArgumentException("A task title is required.", nameof(title));

        lock (StateLock)
        {
            var state = StateStore.Load();
            var list = string.IsNullOrWhiteSpace(listIdOrName)
                ? EnsureDefaultList(state)
                : ResolveList(state, listIdOrName);
            var parsedDueDate = ParseDueDate(dueDate);
            var task = new TodoTask
            {
                ListId = list.Id,
                Title = normalizedTitle,
                Notes = notes ?? string.Empty,
                DueDate = parsedDueDate,
                IsImportant = isImportant,
                IsMyDay = isMyDay || parsedDueDate == DateTime.Today,
                Priority = ParsePriority(priority)
            };
            state.Tasks.Add(task);
            StateStore.Save(state);
            return ToTaskInfo(task, list);
        }
    }

    public TodoTaskInfo SetTaskCompleted(string taskId, bool completed = true)
    {
        lock (StateLock)
        {
            var state = StateStore.Load();
            var task = ResolveTask(state, taskId);
            if (completed && !string.IsNullOrWhiteSpace(task.RepeatKey) && task.RepeatKey != "none")
            {
                RescheduleRepeatingTask(task);
            }
            else
            {
                task.IsCompleted = completed;
                task.CompletedAt = completed ? DateTime.Now : null;
            }

            StateStore.Save(state);
            var list = state.Lists.FirstOrDefault(item => item.Id == task.ListId);
            return ToTaskInfo(task, list);
        }
    }

    public TodoTaskInfo UpdateTask(
        string taskId,
        string? title = null,
        string? notes = null,
        string? dueDate = null,
        bool clearDueDate = false,
        bool? isImportant = null,
        bool? isMyDay = null,
        string? priority = null)
    {
        if (clearDueDate && dueDate is not null)
            throw new ArgumentException("Use either dueDate or clearDueDate, not both.");
        if (title is not null && string.IsNullOrWhiteSpace(title))
            throw new ArgumentException("A task title cannot be empty.", nameof(title));

        lock (StateLock)
        {
            var state = StateStore.Load();
            var task = ResolveTask(state, taskId);
            if (title is not null)
                task.Title = title.Trim();
            if (notes is not null)
                task.Notes = notes;
            if (clearDueDate)
                task.DueDate = null;
            else if (dueDate is not null)
            {
                task.DueDate = ParseDueDate(dueDate);
                if (task.DueDate == DateTime.Today)
                    task.IsMyDay = true;
            }
            if (isImportant.HasValue)
                task.IsImportant = isImportant.Value;
            if (isMyDay.HasValue)
                task.IsMyDay = isMyDay.Value;
            if (priority is not null)
                task.Priority = ParsePriority(priority);

            StateStore.Save(state);
            return ToTaskInfo(task, state.Lists.FirstOrDefault(item => item.Id == task.ListId));
        }
    }

    public TodoTaskInfo DeleteTask(string taskId)
    {
        lock (StateLock)
        {
            var state = StateStore.Load();
            var task = ResolveTask(state, taskId);
            var result = ToTaskInfo(task, state.Lists.FirstOrDefault(item => item.Id == task.ListId));
            state.Tasks.Remove(task);
            StateStore.Save(state);
            return result;
        }
    }

    public TodoListInfo CreateList(string name)
    {
        var normalizedName = name?.Trim();
        if (string.IsNullOrEmpty(normalizedName))
            throw new ArgumentException("A list name is required.", nameof(name));

        lock (StateLock)
        {
            var state = StateStore.Load();
            var list = new TodoList { Name = normalizedName };
            state.Lists.Add(list);
            StateStore.Save(state);
            return new TodoListInfo(list.Id, list.Name, list.ColorKey, 0);
        }
    }

    public TodoListInfo DeleteList(string listIdOrName)
    {
        lock (StateLock)
        {
            var state = StateStore.Load();
            var list = ResolveList(state, listIdOrName);
            if (state.Lists.Count <= 1)
                throw new InvalidOperationException("Todoly must keep at least one list.");

            var result = new TodoListInfo(list.Id, list.Name, list.ColorKey,
                state.Tasks.Count(task => task.ListId == list.Id));
            state.Tasks.RemoveAll(task => task.ListId == list.Id);
            state.Lists.Remove(list);
            StateStore.Save(state);
            StateStore.DeleteBackground(list.BackgroundImagePath);
            return result;
        }
    }

    private static TodoList EnsureDefaultList(AppState state)
    {
        var list = state.Lists.FirstOrDefault();
        if (list is not null)
            return list;

        list = new TodoList { Name = "Tasks", ColorKey = "blue", IconKey = "home" };
        state.Lists.Add(list);
        return list;
    }

    private static TodoList ResolveList(AppState state, string idOrName)
    {
        var byId = state.Lists.FirstOrDefault(list => string.Equals(list.Id, idOrName, StringComparison.Ordinal));
        if (byId is not null)
            return byId;

        var matches = state.Lists.Where(list => string.Equals(list.Name, idOrName, StringComparison.OrdinalIgnoreCase)).ToList();
        return matches.Count switch
        {
            1 => matches[0],
            0 => throw new KeyNotFoundException($"No list matches '{idOrName}'. Use a list ID or exact name."),
            _ => throw new InvalidOperationException($"More than one list is named '{idOrName}'. Use its ID instead.")
        };
    }

    private static TodoTask ResolveTask(AppState state, string taskId)
    {
        if (string.IsNullOrWhiteSpace(taskId))
            throw new ArgumentException("A task ID is required.", nameof(taskId));
        return state.Tasks.FirstOrDefault(task => string.Equals(task.Id, taskId, StringComparison.Ordinal))
            ?? throw new KeyNotFoundException($"No task exists with ID '{taskId}'.");
    }

    private static TaskPriority ParsePriority(string value)
    {
        if (Enum.TryParse<TaskPriority>(value, ignoreCase: true, out var priority) && Enum.IsDefined(priority))
            return priority;
        throw new ArgumentException("Priority must be one of: none, low, medium, high.", nameof(value));
    }

    private static DateTime? ParseDueDate(string? value)
    {
        if (value is null)
            return null;
        if (DateOnly.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
            return date.ToDateTime(TimeOnly.MinValue);
        throw new ArgumentException("Due dates must use the yyyy-MM-dd format.", nameof(value));
    }

    private static TodoTaskInfo ToTaskInfo(TodoTask task, TodoList? list) => new(
        task.Id,
        task.Title,
        task.ListId,
        list?.Name ?? string.Empty,
        task.Notes,
        task.IsCompleted,
        task.IsImportant,
        task.IsMyDay,
        task.DueDate?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        task.Reminder?.ToString("O", CultureInfo.InvariantCulture),
        task.Priority.ToString().ToLowerInvariant(),
        task.GroupName,
        task.RepeatKey,
        task.CreatedAt,
        task.Steps.Select(step => new TodoStepInfo(step.Id, step.Title, step.IsCompleted)).ToList());

    private static void RescheduleRepeatingTask(TodoTask task)
    {
        var today = DateTime.Today;
        var baseDate = task.DueDate?.Date ?? today;
        var originalReminder = task.Reminder;
        DateTime next;

        switch (task.RepeatKey)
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
                var monthGuard = 0;
                while (next < today && monthGuard++ < 240)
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

        task.DueDate = next;
        if (originalReminder.HasValue)
        {
            var reminder = next.Add(originalReminder.Value.TimeOfDay);
            task.Reminder = reminder <= DateTime.Now ? DateTime.Now.AddHours(1) : reminder;
        }
    }
}
