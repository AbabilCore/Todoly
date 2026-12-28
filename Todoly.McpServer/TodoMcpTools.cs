using System.ComponentModel;
using Microsoft.Data.Sqlite;
using ModelContextProtocol;
using ModelContextProtocol.Server;
using Todoly.Services;

[McpServerToolType]
public static class TodoMcpTools
{
    [McpServerTool(Name = "list_lists", ReadOnly = true, OpenWorld = false), Description("List the local Todoly lists and each list's task count.")]
    public static IReadOnlyList<TodoListInfo> ListLists() => Invoke(() => new TodoCommandService().GetLists());

    [McpServerTool(Name = "list_tasks", ReadOnly = true, OpenWorld = false), Description("List active local tasks, optionally filtering by list ID/name and text. Set includeCompleted to include completed tasks.")]
    public static IReadOnlyList<TodoTaskInfo> ListTasks(
        [Description("Optional list ID or exact list name.")] string? listIdOrName = null,
        [Description("Optional case-insensitive substring to find in task titles or notes.")] string? search = null,
        [Description("Whether completed tasks should be included.")] bool includeCompleted = false) =>
        Invoke(() => new TodoCommandService().GetTasks(listIdOrName, search, includeCompleted));

    [McpServerTool(Name = "add_task", Destructive = false, OpenWorld = false), Description("Add a task to the local Todoly database. Dates use yyyy-MM-dd.")]
    public static TodoTaskInfo AddTask(
        [Description("Non-empty task title.")] string title,
        [Description("Optional list ID or exact list name; defaults to the first list.")] string? listIdOrName = null,
        [Description("Optional task notes.")] string? notes = null,
        [Description("Optional due date in yyyy-MM-dd format.")] string? dueDate = null,
        [Description("Mark the task important.")] bool isImportant = false,
        [Description("Add the task to My Day.")] bool isMyDay = false,
        [Description("Priority: none, low, medium, or high.")] string priority = "none") =>
        Invoke(() => new TodoCommandService().AddTask(title, listIdOrName, notes, dueDate, isImportant, isMyDay, priority));

    [McpServerTool(Name = "complete_task", OpenWorld = false), Description("Complete or reopen a task by its exact task ID. Completing a repeating task schedules its next occurrence.")]
    public static TodoTaskInfo CompleteTask(
        [Description("Exact task ID returned by list_tasks or add_task.")] string taskId,
        [Description("Set false to reopen the task.")] bool completed = true) =>
        Invoke(() => new TodoCommandService().SetTaskCompleted(taskId, completed));

    [McpServerTool(Name = "update_task", OpenWorld = false), Description("Update fields on an existing task. Omitted fields are left unchanged; dueDate uses yyyy-MM-dd.")]
    public static TodoTaskInfo UpdateTask(
        [Description("Exact task ID returned by list_tasks or add_task.")] string taskId,
        [Description("Optional replacement title.")] string? title = null,
        [Description("Optional replacement notes; an empty string clears notes.")] string? notes = null,
        [Description("Optional due date in yyyy-MM-dd format.")] string? dueDate = null,
        [Description("Clear the due date. Do not combine with dueDate.")] bool clearDueDate = false,
        [Description("Optional important flag.")] bool? isImportant = null,
        [Description("Optional My Day flag.")] bool? isMyDay = null,
        [Description("Optional priority: none, low, medium, or high.")] string? priority = null) =>
        Invoke(() => new TodoCommandService().UpdateTask(taskId, title, notes, dueDate, clearDueDate, isImportant, isMyDay, priority));

    [McpServerTool(Name = "delete_task", OpenWorld = false), Description("Permanently delete a task by its exact task ID.")]
    public static TodoTaskInfo DeleteTask(
        [Description("Exact task ID returned by list_tasks.")] string taskId) =>
        Invoke(() => new TodoCommandService().DeleteTask(taskId));

    [McpServerTool(Name = "create_list", Destructive = false, OpenWorld = false), Description("Create a new local Todoly list.")]
    public static TodoListInfo CreateList([Description("Non-empty list name.")] string name) =>
        Invoke(() => new TodoCommandService().CreateList(name));

    [McpServerTool(Name = "delete_list", OpenWorld = false), Description("Permanently delete a list and all of its tasks. The final remaining list cannot be deleted.")]
    public static TodoListInfo DeleteList(
        [Description("List ID or exact list name. The operation also deletes every task in that list.")] string listIdOrName) =>
        Invoke(() => new TodoCommandService().DeleteList(listIdOrName));

    private static T Invoke<T>(Func<T> action)
    {
        try
        {
            return action();
        }
        catch (Exception exception) when (exception is ArgumentException or InvalidOperationException or
                                          KeyNotFoundException or FormatException or IOException or
                                          UnauthorizedAccessException or SqliteException)
        {
            throw new McpException(exception.Message, exception);
        }
    }
}
