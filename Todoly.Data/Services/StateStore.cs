using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Todoly.Models;

namespace Todoly.Services;

public sealed class AppState
{
    public int Version { get; set; } = 1;
    public string UserName { get; set; } = "Local profile";
    public string UserEmail { get; set; } = string.Empty;
    public string Theme { get; set; } = "System";
    public bool UseSystemAccent { get; set; } = true;
    public string LastOpenedDate { get; set; } = string.Empty;
    public bool MinimizeToTray { get; set; } = true;
    public bool StartWithSystem { get; set; }

    public bool ShowMyDay { get; set; } = true;
    public bool ShowImportant { get; set; } = true;
    public bool ShowPlanned { get; set; } = true;
    public bool ShowAll { get; set; } = true;
    public bool ShowAssigned { get; set; } = true;

    public bool ReminderNotifications { get; set; } = true;
    public bool DailySummary { get; set; } = false;
    public bool CompletionChime { get; set; } = true;

    public Dictionary<string, SmartListAppearance> SmartListAppearances { get; set; } = new();
    public List<TodoListGroup> ListGroups { get; set; } = new();
    public List<TodoList> Lists { get; set; } = new();
    public List<TodoTask> Tasks { get; set; } = new();
}

public static class StateStore
{
    public static string DataDirectory
    {
        get
        {
            var configuredDirectory = Environment.GetEnvironmentVariable("TODOLY_DATA_DIRECTORY");
            if (!string.IsNullOrWhiteSpace(configuredDirectory))
                return Path.GetFullPath(configuredDirectory);

            try
            {
                var root = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                if (!string.IsNullOrWhiteSpace(root))
                    return Path.Combine(root, "Todoly");
            }
            catch
            {
                // Fall through to the temp directory below.
            }

            return Path.Combine(Path.GetTempPath(), "Todoly");
        }
    }

    public static string DataFile => Path.Combine(DataDirectory, "todoly.db");

    public static AppState Load() => SqliteStateRepository.Load(DataFile);

    public static void Save(AppState state) => SqliteStateRepository.Save(DataFile, state);

    public static void DeleteSavedState()
    {
        try
        {
            if (File.Exists(DataFile))
                File.Delete(DataFile);
        }
        catch
        {
            // Ignore cleanup errors.
        }
    }

    public static async Task<string?> SaveBackgroundAsync(string listId, string fileName, Stream source)
    {
        try
        {
            var safeId = string.Concat(listId.Select(c => char.IsLetterOrDigit(c) ? c : '_'));
            if (string.IsNullOrEmpty(safeId))
                safeId = Guid.NewGuid().ToString("N");

            var directory = Path.Combine(DataDirectory, "Backgrounds");
            Directory.CreateDirectory(directory);

            foreach (var oldFile in Directory.GetFiles(directory, safeId + ".*"))
                File.Delete(oldFile);

            var extension = Path.GetExtension(fileName);
            if (string.IsNullOrEmpty(extension))
                extension = ".jpg";
            var destinationPath = Path.Combine(directory, safeId + extension.ToLowerInvariant());

            await using var destination = File.Create(destinationPath);
            await source.CopyToAsync(destination);
            await destination.FlushAsync();
            return destinationPath;
        }
        catch
        {
            return null;
        }
    }

    public static void DeleteBackground(string path)
    {
        try
        {
            if (!string.IsNullOrEmpty(path) && File.Exists(path))
                File.Delete(path);
        }
        catch
        {
            // Ignore cleanup failures.
        }
    }
}


