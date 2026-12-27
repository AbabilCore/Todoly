using System;

namespace Todoly.Services;

public static class DisplayFormat
{
    public static string DueDate(DateTime? date)
    {
        if (date is null)
            return string.Empty;

        var d = date.Value.Date;
        var today = DateTime.Today;
        if (d == today)
            return "Today";
        if (d == today.AddDays(1))
            return "Tomorrow";
        if (d == today.AddDays(-1))
            return "Yesterday";
        if (d > today && d <= today.AddDays(6))
            return d.ToString("dddd");
        if (d.Year == today.Year)
            return d.ToString("MMM d");
        return d.ToString("MMM d, yyyy");
    }

    public static string Reminder(DateTime? reminder)
    {
        if (reminder is null)
            return string.Empty;
        return $"{DueDate(reminder)}, {reminder.Value:h:mm tt}";
    }

    public static string RepeatName(string? repeatKey) => repeatKey switch
    {
        "daily" => "daily",
        "weekdays" => "every weekday",
        "weekly" => "weekly",
        "monthly" => "monthly",
        "yearly" => "yearly",
        _ => string.Empty
    };

    public static string RepeatLabel(string? repeatKey) => repeatKey switch
    {
        "daily" => "Every day",
        "weekdays" => "Every weekday",
        "weekly" => "Every week",
        "monthly" => "Every month",
        "yearly" => "Every year",
        _ => "Does not repeat"
    };

    public static string StepProgress(int completed, int total)
    {
        if (total <= 0)
            return string.Empty;
        return $"{completed} of {total}";
    }

    public static string PlannedGroupHeader(DateTime date)
    {
        var d = date.Date;
        var today = DateTime.Today;
        if (d < today)
            return d.Year == today.Year ? $"Earlier · {d:MMM d}" : $"Earlier · {d:MMM d, yyyy}";
        if (d == today)
            return "Today";
        if (d == today.AddDays(1))
            return "Tomorrow";
        if (d > today && d <= today.AddDays(6))
            return d.ToString("dddd");
        if (d.Year == today.Year)
            return d.ToString("dddd, MMM d");
        return d.ToString("dddd, MMM d, yyyy");
    }

    public static string DueDateAction(DateTime? date)
    {
        if (date is null)
            return "Due date";
        var d = date.Value.Date;
        var today = DateTime.Today;
        if (d == today)
            return "Due today";
        if (d == today.AddDays(1))
            return "Due tomorrow";
        return $"Due {DueDate(date)}";
    }
}
