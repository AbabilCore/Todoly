using System.Text.Json;
using Todoly.Services;

internal static class TodolyCommandLine
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };
    private static readonly TodoCommandService Tasks = new();

    public static int Run(string[] args)
    {
        try
        {
            if (args.Length == 0 || args[0] is "--help" or "-h" or "help")
            {
                PrintHelp();
                return 0;
            }

            if (args[0] is "--version" or "-v")
            {
                Console.WriteLine("Todoly CLI 1.0");
                return 0;
            }

            var command = args[0].ToLowerInvariant();
            var commandArgs = args[1..];
            return command switch
            {
                "tasks" or "list-tasks" => ListTasks(commandArgs),
                "lists" or "list-lists" => ListLists(commandArgs),
                "add" or "add-task" => AddTask(commandArgs),
                "complete" or "complete-task" => CompleteTask(commandArgs),
                "update" or "update-task" => UpdateTask(commandArgs),
                "delete" or "delete-task" => DeleteTask(commandArgs),
                "create-list" => CreateList(commandArgs),
                "delete-list" => DeleteList(commandArgs),
                "mcp" => ManageMcpServer(commandArgs),
                _ => throw new ArgumentException($"Unknown command '{args[0]}'. Run 'todoly help' for usage.")
            };
        }
        catch (Exception exception) when (exception is ArgumentException or InvalidOperationException or
                                          KeyNotFoundException or IOException or UnauthorizedAccessException or
                                          Microsoft.Data.Sqlite.SqliteException or HttpRequestException or
                                          TimeoutException or System.ComponentModel.Win32Exception or TaskCanceledException)
        {
            Console.Error.WriteLine($"todoly: {exception.Message}");
            return 1;
        }
    }

    private static int ListTasks(string[] args)
    {
        var options = ParseOptions(args, ["list", "search", "view"], ["include-completed", "json"]);
        var view = options.GetValueOrDefault("view", "all");
        var tasks = Tasks.GetTasks(options.GetValueOrDefault("list"), options.GetValueOrDefault("search"),
            options.ContainsKey("include-completed"));
        tasks = view.ToLowerInvariant() switch
        {
            "all" => tasks,
            "my-day" => tasks.Where(task => task.IsMyDay).ToList(),
            "important" => tasks.Where(task => task.IsImportant).ToList(),
            "planned" => tasks.Where(task => task.DueDate is not null || task.Reminder is not null).ToList(),
            _ => throw new ArgumentException("--view must be one of: all, my-day, important, planned.")
        };

        if (options.ContainsKey("json"))
            PrintJson(tasks);
        else if (tasks.Count == 0)
            Console.WriteLine("No matching tasks.");
        else
            foreach (var task in tasks)
                Console.WriteLine($"{(task.IsCompleted ? "[x]" : "[ ]")} {task.Title}  [{task.Id}]  list={task.ListName}  due={task.DueDate ?? "-"}  priority={task.Priority}  important={task.IsImportant}  my-day={task.IsMyDay}");
        return 0;
    }

    private static int ListLists(string[] args)
    {
        var options = ParseOptions(args, [], ["json"]);
        var lists = Tasks.GetLists();
        if (options.ContainsKey("json"))
            PrintJson(lists);
        else if (lists.Count == 0)
            Console.WriteLine("No lists.");
        else
            foreach (var list in lists)
                Console.WriteLine($"{list.Name}  [{list.Id}]  tasks={list.TaskCount}");
        return 0;
    }

    private static int AddTask(string[] args)
    {
        var (title, optionArgs) = TakeLeadingText(args, "task title");
        var options = ParseOptions(optionArgs, ["list", "notes", "due", "priority"], ["important", "my-day", "json"]);
        var task = Tasks.AddTask(title, options.GetValueOrDefault("list"), options.GetValueOrDefault("notes"),
            options.GetValueOrDefault("due"), options.ContainsKey("important"), options.ContainsKey("my-day"),
            options.GetValueOrDefault("priority", "none"));
        WriteResult(task, options.ContainsKey("json"));
        return 0;
    }

    private static int CompleteTask(string[] args)
    {
        var (taskId, optionArgs) = TakeLeadingText(args, "task ID", single: true);
        var options = ParseOptions(optionArgs, [], ["reopen", "json"]);
        var task = Tasks.SetTaskCompleted(taskId, completed: !options.ContainsKey("reopen"));
        WriteResult(task, options.ContainsKey("json"));
        return 0;
    }

    private static int UpdateTask(string[] args)
    {
        var (taskId, optionArgs) = TakeLeadingText(args, "task ID", single: true);
        var options = ParseOptions(optionArgs, ["title", "notes", "due", "priority"],
            ["clear-due", "important", "not-important", "my-day", "not-my-day", "json"]);
        if (options.ContainsKey("important") && options.ContainsKey("not-important"))
            throw new ArgumentException("Use only one of --important or --not-important.");
        if (options.ContainsKey("my-day") && options.ContainsKey("not-my-day"))
            throw new ArgumentException("Use only one of --my-day or --not-my-day.");
        if (options.ContainsKey("clear-due") && options.ContainsKey("due"))
            throw new ArgumentException("Use only one of --due or --clear-due.");

        var task = Tasks.UpdateTask(taskId,
            title: options.GetValueOrDefault("title"),
            notes: options.GetValueOrDefault("notes"),
            dueDate: options.GetValueOrDefault("due"),
            clearDueDate: options.ContainsKey("clear-due"),
            isImportant: options.ContainsKey("important") ? true : options.ContainsKey("not-important") ? false : null,
            isMyDay: options.ContainsKey("my-day") ? true : options.ContainsKey("not-my-day") ? false : null,
            priority: options.GetValueOrDefault("priority"));
        WriteResult(task, options.ContainsKey("json"));
        return 0;
    }

    private static int DeleteTask(string[] args)
    {
        var (taskId, optionArgs) = TakeLeadingText(args, "task ID", single: true);
        var options = ParseOptions(optionArgs, [], ["json"]);
        WriteResult(Tasks.DeleteTask(taskId), options.ContainsKey("json"));
        return 0;
    }

    private static int CreateList(string[] args)
    {
        var (name, optionArgs) = TakeLeadingText(args, "list name");
        var options = ParseOptions(optionArgs, [], ["json"]);
        WriteResult(Tasks.CreateList(name), options.ContainsKey("json"));
        return 0;
    }

    private static int DeleteList(string[] args)
    {
        var (listIdOrName, optionArgs) = TakeLeadingText(args, "list ID or name");
        var options = ParseOptions(optionArgs, [], ["json"]);
        WriteResult(Tasks.DeleteList(listIdOrName), options.ContainsKey("json"));
        return 0;
    }

    private static int ManageMcpServer(string[] args)
    {
        if (args.Length != 1 || args[0] is not ("status" or "start" or "stop"))
            throw new ArgumentException("Usage: todoly mcp <status|start|stop>.");

        var status = args[0] switch
        {
            "status" => McpServerController.GetStatusAsync().GetAwaiter().GetResult(),
            "start" => McpServerController.StartAsync().GetAwaiter().GetResult(),
            _ => McpServerController.StopAsync().GetAwaiter().GetResult()
        };
        Console.WriteLine(status.IsRunning
            ? $"MCP server running at {status.Endpoint} (PID {status.ProcessId}, {(status.IsManaged ? "managed" : "external")})."
            : "MCP server stopped.");
        return 0;
    }

    private static Dictionary<string, string> ParseOptions(string[] args, string[] valueOptions, string[] flags)
    {
        var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var allowedValues = valueOptions.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var allowedFlags = flags.ToHashSet(StringComparer.OrdinalIgnoreCase);
        for (var index = 0; index < args.Length; index++)
        {
            var argument = args[index];
            if (!argument.StartsWith("--", StringComparison.Ordinal))
                throw new ArgumentException($"Unexpected argument '{argument}'.");
            var name = argument[2..];
            if (allowedFlags.Contains(name))
            {
                if (!values.TryAdd(name, string.Empty))
                    throw new ArgumentException($"Option '--{name}' was specified more than once.");
                continue;
            }
            if (!allowedValues.Contains(name))
                throw new ArgumentException($"Unknown option '{argument}'.");
            if (++index >= args.Length || args[index].StartsWith("--", StringComparison.Ordinal))
                throw new ArgumentException($"Option '{argument}' requires a value.");
            if (!values.TryAdd(name, args[index]))
                throw new ArgumentException($"Option '{argument}' was specified more than once.");
        }
        return values;
    }

    private static (string Text, string[] Remaining) TakeLeadingText(string[] args, string description, bool single = false)
    {
        var optionIndex = Array.FindIndex(args, argument => argument.StartsWith("--", StringComparison.Ordinal));
        if (optionIndex == 0)
            throw new ArgumentException($"A {description} is required.");
        var textLength = optionIndex < 0 ? args.Length : optionIndex;
        if (textLength == 0)
            throw new ArgumentException($"A {description} is required.");
        if (single && textLength != 1)
            throw new ArgumentException($"Provide one {description}; quote it if it contains spaces.");
        return (string.Join(' ', args.Take(textLength)), args.Skip(textLength).ToArray());
    }

    private static void WriteResult(TodoTaskInfo result, bool json)
    {
        if (json)
            PrintJson(result);
        else
            Console.WriteLine($"{result.Title} [{result.Id}]  list={result.ListName}  due={result.DueDate ?? "-"}  priority={result.Priority}  important={result.IsImportant}  my-day={result.IsMyDay}");
    }

    private static void WriteResult(TodoListInfo result, bool json)
    {
        if (json)
            PrintJson(result);
        else
            Console.WriteLine($"{result.Name} [{result.Id}]  tasks={result.TaskCount}");
    }

    private static void PrintJson<T>(T value) => Console.WriteLine(JsonSerializer.Serialize(value, JsonOptions));

    private static void PrintHelp()
    {
        Console.WriteLine("Todoly — interactive TUI and command-line task manager");
        Console.WriteLine();
        Console.WriteLine("Run without arguments for the interactive TUI, or use a command:");
        Console.WriteLine("  todoly tasks [--view all|my-day|important|planned] [--list ID|NAME] [--search TEXT] [--include-completed] [--json]");
        Console.WriteLine("  todoly lists [--json]");
        Console.WriteLine("  todoly add TITLE [--list ID|NAME] [--notes TEXT] [--due YYYY-MM-DD] [--important] [--my-day] [--priority none|low|medium|high] [--json]");
        Console.WriteLine("  todoly complete TASK_ID [--reopen] [--json]");
        Console.WriteLine("  todoly update TASK_ID [--title TEXT] [--notes TEXT] [--due YYYY-MM-DD|--clear-due] [--important|--not-important] [--my-day|--not-my-day] [--priority LEVEL] [--json]");
        Console.WriteLine("  todoly delete TASK_ID [--json]");
        Console.WriteLine("  todoly create-list NAME [--json]");
        Console.WriteLine("  todoly delete-list ID|NAME [--json]");
        Console.WriteLine("  todoly mcp status|start|stop");
        Console.WriteLine();
        Console.WriteLine("Use TODOLY_DATA_DIRECTORY to select the shared local data profile.");
    }
}
