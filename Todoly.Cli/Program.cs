using Microsoft.Data.Sqlite;
using Spectre.Console;
using Todoly.Services;

return await TodolyTui.RunAsync(args);

internal static class TodolyTui
{
    private static readonly TodoCommandService Tasks = new();
    private static readonly string[] MainChoices =
    [
        "View tasks",
        "Add a task",
        "Create a list",
        "Manage MCP server",
        "Quit"
    ];

    public static async Task<int> RunAsync(string[] args)
    {
        if (args.Length > 0)
            return TodolyCommandLine.Run(args);

        if (!AnsiConsole.Console.Profile.Capabilities.Interactive)
        {
            AnsiConsole.MarkupLine("[red]Todoly needs an interactive terminal. Run it from a terminal window.[/]");
            return 2;
        }

        while (true)
        {
            try
            {
                DrawHeader();
                var choice = AnsiConsole.Prompt(new SelectionPrompt<string>()
                    .Title("[cyan]What would you like to do?[/]")
                    .PageSize(8)
                    .AddChoices(MainChoices));

                switch (choice)
                {
                    case "View tasks":
                        ViewTasks();
                        break;
                    case "Add a task":
                        AddTask();
                        break;
                    case "Create a list":
                        CreateList();
                        break;
                    case "Manage MCP server":
                        await ManageMcpServerAsync();
                        break;
                    case "Quit":
                        return 0;
                }
            }
            catch (Exception exception) when (exception is ArgumentException or InvalidOperationException or
                                              KeyNotFoundException or IOException or UnauthorizedAccessException or
                                              HttpRequestException or TimeoutException or SqliteException or
                                              System.ComponentModel.Win32Exception or TaskCanceledException)
            {
                AnsiConsole.MarkupLine($"[red]Could not complete that action:[/] {Markup.Escape(exception.Message)}");
                AnsiConsole.MarkupLine("Press any key to return to the menu.");
                Console.ReadKey(intercept: true);
            }
        }
    }

    private static void DrawHeader()
    {
        AnsiConsole.Clear();
        AnsiConsole.Write(new FigletText("TODOLY").Color(Color.DodgerBlue1));
        AnsiConsole.Write(new Rule("[grey]Your tasks, in one place[/]") { Justification = Justify.Left });
        var lists = Tasks.GetLists();
        var activeCount = Tasks.GetTasks().Count;
        AnsiConsole.MarkupLine($"[grey]{activeCount} active tasks · {lists.Count} lists · shared local profile[/]");
        AnsiConsole.MarkupLine($"[grey]Database: {Markup.Escape(StateStore.DataFile)}[/]");
        AnsiConsole.WriteLine();
    }

    private static void ViewTasks()
    {
        var lists = Tasks.GetLists();
        const string searchChoice = "Search tasks";
        var viewChoices = new[] { "My Day (smart view)", "Important (smart view)", "Planned (smart view)", "All tasks (smart view)" };
        var listChoices = lists.Select(list => $"{Markup.Escape(list.Name)}  [grey]({list.TaskCount} · {list.Id[..8]})[/]").ToList();
        var selected = AnsiConsole.Prompt(new SelectionPrompt<string>()
            .Title("[cyan]Choose a smart view, list, or search[/]")
            .PageSize(12)
            .AddChoices(viewChoices.Concat(listChoices).Append(searchChoice).Append("Back")));
        if (selected == "Back")
            return;

        IReadOnlyList<TodoTaskInfo> tasks;
        if (selected == searchChoice)
        {
            var query = AnsiConsole.Prompt(new TextPrompt<string>("[cyan]Search tasks[/]").PromptStyle("cyan"));
            tasks = Tasks.GetTasks(search: query, includeCompleted: true);
        }
        else if (viewChoices.Contains(selected, StringComparer.Ordinal))
        {
            tasks = Tasks.GetTasks(includeCompleted: true);
            tasks = selected switch
            {
                "My Day (smart view)" => tasks.Where(task => task.IsMyDay).ToList(),
                "Important (smart view)" => tasks.Where(task => task.IsImportant).ToList(),
                "Planned (smart view)" => tasks.Where(task => task.DueDate is not null || task.Reminder is not null).ToList(),
                _ => tasks
            };
        }
        else
        {
            var selectedIndex = listChoices.IndexOf(selected);
            tasks = Tasks.GetTasks(lists[selectedIndex].Id, includeCompleted: true);
        }
        AnsiConsole.Clear();
        AnsiConsole.Write(new Rule($"[cyan]{Markup.Escape(selected)}[/]") { Justification = Justify.Left });
        if (tasks.Count == 0)
        {
            AnsiConsole.MarkupLine("[grey]No tasks here yet. Add one from the main menu.[/]");
            WaitForKey();
            return;
        }

        var table = new Table().Border(TableBorder.Rounded);
        table.AddColumn("Status");
        table.AddColumn("Task");
        table.AddColumn("List");
        table.AddColumn("Due");
        table.AddColumn("Priority");
        table.AddColumn("Flags");
        foreach (var task in tasks)
            table.AddRow(task.IsCompleted ? "[green]Done[/]" : "[yellow]Open[/]",
                Markup.Escape(task.Title), Markup.Escape(task.ListName), task.DueDate ?? "—", task.Priority,
                string.Join(", ", new[] { task.IsMyDay ? "My Day" : null, task.IsImportant ? "Important" : null }.Where(value => value is not null)));
        AnsiConsole.Write(table);

        var taskChoices = tasks.Select(task => $"{(task.IsCompleted ? "✓" : "○")} {Markup.Escape(task.Title)}  [grey]({task.Id[..8]})[/]").ToList();
        var selectedTask = AnsiConsole.Prompt(new SelectionPrompt<string>()
            .Title("[cyan]Choose a task to manage[/]")
            .PageSize(12)
            .AddChoices(taskChoices.Append("Back")));
        if (selectedTask == "Back")
            return;

        var taskIndex = taskChoices.IndexOf(selectedTask);
        ManageTask(tasks[taskIndex]);
    }

    private static void ManageTask(TodoTaskInfo task)
    {
        var choices = new[]
        {
            task.IsCompleted ? "Reopen task" : "Complete task",
            task.IsMyDay ? "Remove from My Day" : "Add to My Day",
            task.IsImportant ? "Remove important flag" : "Mark important",
            "Edit task details",
            "Delete task",
            "Back"
        };
        var choice = AnsiConsole.Prompt(new SelectionPrompt<string>()
            .Title($"[cyan]{Markup.Escape(task.Title)}[/]")
            .AddChoices(choices));
        switch (choice)
        {
            case "Reopen task":
                Tasks.SetTaskCompleted(task.Id, false);
                AnsiConsole.MarkupLine("[green]Task reopened.[/]");
                WaitForKey();
                break;
            case "Complete task":
                Tasks.SetTaskCompleted(task.Id);
                AnsiConsole.MarkupLine("[green]Task completed.[/]");
                WaitForKey();
                break;
            case "Add to My Day":
            case "Remove from My Day":
                Tasks.UpdateTask(task.Id, isMyDay: !task.IsMyDay);
                AnsiConsole.MarkupLine(task.IsMyDay ? "[green]Removed from My Day.[/]" : "[green]Added to My Day.[/]");
                WaitForKey();
                break;
            case "Mark important":
            case "Remove important flag":
                Tasks.UpdateTask(task.Id, isImportant: !task.IsImportant);
                AnsiConsole.MarkupLine(task.IsImportant ? "[green]Important flag removed.[/]" : "[green]Marked important.[/]");
                WaitForKey();
                break;
            case "Edit task details":
                EditTaskDetails(task);
                break;
            case "Delete task":
                if (AnsiConsole.Confirm($"Permanently delete '[yellow]{Markup.Escape(task.Title)}[/]'?"))
                {
                    Tasks.DeleteTask(task.Id);
                    AnsiConsole.MarkupLine("[green]Task deleted.[/]");
                    WaitForKey();
                }
                break;
        }
    }

    private static void EditTaskDetails(TodoTaskInfo task)
    {
        var title = AnsiConsole.Prompt(new TextPrompt<string>("[cyan]Task name[/]").DefaultValue(task.Title));
        var notes = AnsiConsole.Prompt(new TextPrompt<string>("[cyan]Notes (leave blank to clear)[/]").DefaultValue(task.Notes).AllowEmpty());
        var dueDate = AnsiConsole.Prompt(new TextPrompt<string>("[cyan]Due date (YYYY-MM-DD, blank to clear)[/]").DefaultValue(task.DueDate ?? string.Empty).AllowEmpty());
        if (dueDate.Length > 0 && !DateOnly.TryParseExact(dueDate, "yyyy-MM-dd", out _))
            throw new ArgumentException("Use the YYYY-MM-DD date format.");
        var priority = AnsiConsole.Prompt(new SelectionPrompt<string>()
            .Title("[cyan]Priority[/]")
            .AddChoices("none", "low", "medium", "high"));
        Tasks.UpdateTask(task.Id, title: title, notes: notes, dueDate: dueDate.Length == 0 ? null : dueDate,
            clearDueDate: dueDate.Length == 0 && task.DueDate is not null, priority: priority);
        AnsiConsole.MarkupLine("[green]Task updated.[/]");
        WaitForKey();
    }

    private static void AddTask()
    {
        var title = AnsiConsole.Prompt(new TextPrompt<string>("[cyan]Task name[/]").PromptStyle("cyan")
            .Validate(value => string.IsNullOrWhiteSpace(value)
                ? ValidationResult.Error("Enter a task name.")
                : ValidationResult.Success()));
        var lists = Tasks.GetLists();
        if (lists.Count == 0)
            lists = new[] { Tasks.CreateList("Tasks") };
        var listChoices = lists.Select(list => $"{Markup.Escape(list.Name)}  [grey]({list.Id[..8]})[/]").ToList();
        var selectedList = AnsiConsole.Prompt(new SelectionPrompt<string>()
            .Title("[cyan]Add it to which list?[/]")
            .AddChoices(listChoices));
        var notes = AnsiConsole.Prompt(new TextPrompt<string>("Notes [grey](optional)[/]:").AllowEmpty());
        var dueDate = AnsiConsole.Prompt(new TextPrompt<string>("Due date [grey](YYYY-MM-DD, optional)[/]:").AllowEmpty());
        if (dueDate.Length > 0 && !DateOnly.TryParseExact(dueDate, "yyyy-MM-dd", out _))
            throw new ArgumentException("Use the YYYY-MM-DD date format.");
        var priority = AnsiConsole.Prompt(new SelectionPrompt<string>()
            .Title("[cyan]Priority[/]")
            .AddChoices("none", "low", "medium", "high"));
        var important = AnsiConsole.Confirm("Mark this task important?", defaultValue: false);
        var myDay = AnsiConsole.Confirm("Add this task to My Day?", defaultValue: false);
        var task = Tasks.AddTask(title, lists[listChoices.IndexOf(selectedList)].Id, notes: notes,
            dueDate: dueDate.Length == 0 ? null : dueDate, isImportant: important, isMyDay: myDay, priority: priority);
        AnsiConsole.MarkupLine($"[green]Added:[/] {Markup.Escape(task.Title)}");
        WaitForKey();
    }

    private static void CreateList()
    {
        var name = AnsiConsole.Prompt(new TextPrompt<string>("[cyan]New list name[/]").PromptStyle("cyan")
            .Validate(value => string.IsNullOrWhiteSpace(value)
                ? ValidationResult.Error("Enter a list name.")
                : ValidationResult.Success()));
        var list = Tasks.CreateList(name);
        AnsiConsole.MarkupLine($"[green]Created list:[/] {Markup.Escape(list.Name)}");
        WaitForKey();
    }

    private static async Task ManageMcpServerAsync()
    {
        var status = await McpServerController.GetStatusAsync();
        AnsiConsole.MarkupLine(status.IsRunning
            ? $"[green]MCP server is running.[/] {Markup.Escape(status.Endpoint)}"
            : "[grey]MCP server is stopped.[/]");
        if (status.IsRunning && !status.IsManaged)
            AnsiConsole.MarkupLine("[grey]This server was started independently; Todoly can't stop it from here.[/]");

        var choices = status.IsRunning
            ? status.IsManaged
                ? new[] { "Stop MCP server", "Refresh status", "Back" }
                : new[] { "Refresh status", "Back" }
            : new[] { "Start MCP server", "Refresh status", "Back" };
        var choice = AnsiConsole.Prompt(new SelectionPrompt<string>()
            .Title("[cyan]Standalone MCP server[/]")
            .AddChoices(choices));
        if (choice == "Start MCP server")
        {
            status = await AnsiConsole.Status().StartAsync("Starting MCP server...", _ => McpServerController.StartAsync());
            AnsiConsole.MarkupLine($"[green]Server ready:[/] {Markup.Escape(status.Endpoint)}");
            AnsiConsole.MarkupLine("Configure MCP clients to use the Streamable HTTP endpoint shown above.");
            WaitForKey();
        }
        else if (choice == "Stop MCP server")
        {
            await AnsiConsole.Status().StartAsync("Stopping MCP server...", _ => McpServerController.StopAsync());
            AnsiConsole.MarkupLine("[green]MCP server stopped.[/]");
            WaitForKey();
        }
    }

    private static void WaitForKey()
    {
        AnsiConsole.MarkupLine("[grey]Press any key to continue.[/]");
        Console.ReadKey(intercept: true);
    }

    private static void PrintHelp()
    {
        AnsiConsole.MarkupLine("[bold cyan]Todoly TUI[/] — an interactive terminal app for your local tasks.");
        AnsiConsole.MarkupLine("Run [yellow]dotnet run --project Todoly.Cli/Todoly.Cli.csproj[/] in a terminal to open the menu.");
        AnsiConsole.MarkupLine("Use the arrow keys to navigate, Enter to select, and Ctrl+C to exit.");
        AnsiConsole.MarkupLine("The standalone MCP server can also be started or stopped from Todoly Desktop Settings.");
    }
}
