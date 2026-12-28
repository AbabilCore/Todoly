using System;
using System.IO;
using System.Linq;
using System.Security;
using System.Text;
using System.Xml.Linq;
using Microsoft.Win32;

namespace Todoly.Desktop;

internal static class DesktopStartupService
{
    private const string WindowsRunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string WindowsValueName = "Todoly";
    private const string LaunchAgentLabel = "com.todoly.desktop";

    public static string? SetEnabled(bool enabled)
    {
        try
        {
            if (OperatingSystem.IsWindows())
                SetWindowsEnabled(enabled);
            else if (OperatingSystem.IsLinux())
                SetLinuxEnabled(enabled);
            else if (OperatingSystem.IsMacOS())
                SetMacOsEnabled(enabled);
            else
                return "Automatic startup is not supported on this platform.";

            return null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or
                                          SecurityException or NotSupportedException or InvalidOperationException)
        {
            var action = enabled ? "enable" : "disable";
            return $"Could not {action} Todoly at system sign-in: {exception.Message}";
        }
    }

    private static void SetWindowsEnabled(bool enabled)
    {
        if (!OperatingSystem.IsWindows())
            throw new PlatformNotSupportedException();

        if (!enabled)
        {
            using var existingKey = Registry.CurrentUser.OpenSubKey(WindowsRunKey, writable: true);
            existingKey?.DeleteValue(WindowsValueName, throwOnMissingValue: false);
            return;
        }

        using var key = Registry.CurrentUser.CreateSubKey(WindowsRunKey, writable: true)
            ?? throw new IOException("The current-user startup registry key could not be opened.");
        var (executable, arguments) = GetLaunchCommand();
        key.SetValue(WindowsValueName,
            string.Join(" ", new[] { executable }.Concat(arguments).Select(QuoteWindowsArgument)), RegistryValueKind.String);
    }

    private static void SetLinuxEnabled(bool enabled)
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (string.IsNullOrWhiteSpace(home))
            throw new IOException("The user home directory could not be determined.");

        var path = Path.Combine(home, ".config", "autostart", "todoly.desktop");
        if (!enabled)
        {
            if (File.Exists(path))
                File.Delete(path);
            return;
        }

        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var (executable, arguments) = GetLaunchCommand();
        var command = string.Join(" ", new[] { executable }.Concat(arguments).Select(QuoteDesktopArgument));
        File.WriteAllText(path, $"[Desktop Entry]\nType=Application\nName=Todoly\nExec={command}\nX-GNOME-Autostart-enabled=true\n");
    }

    private static void SetMacOsEnabled(bool enabled)
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (string.IsNullOrWhiteSpace(home))
            throw new IOException("The user home directory could not be determined.");

        var path = Path.Combine(home, "Library", "LaunchAgents", LaunchAgentLabel + ".plist");
        if (!enabled)
        {
            if (File.Exists(path))
                File.Delete(path);
            return;
        }

        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var (executable, arguments) = GetLaunchCommand();
        var programArguments = new XElement("array",
            new[] { executable }.Concat(arguments).Select(argument => new XElement("string", argument)));
        new XDocument(
            new XElement("plist", new XAttribute("version", "1.0"),
                new XElement("dict",
                    new XElement("key", "Label"), new XElement("string", LaunchAgentLabel),
                    new XElement("key", "ProgramArguments"), programArguments,
                    new XElement("key", "RunAtLoad"), new XElement("true"))))
            .Save(path);
    }

    private static (string Executable, string[] Arguments) GetLaunchCommand()
    {
        var processPath = Environment.ProcessPath;
        if (string.IsNullOrWhiteSpace(processPath))
            throw new InvalidOperationException("The Todoly executable path could not be determined.");

        return (Path.GetFullPath(processPath), Environment.GetCommandLineArgs().Skip(1).ToArray());
    }

    private static string QuoteWindowsArgument(string argument)
    {
        var builder = new StringBuilder("\"");
        var backslashes = 0;
        foreach (var character in argument)
        {
            if (character == '\\')
            {
                backslashes++;
                continue;
            }

            if (character == '"')
                builder.Append('\\', backslashes * 2 + 1);
            else
                builder.Append('\\', backslashes);

            builder.Append(character);
            backslashes = 0;
        }

        builder.Append('\\', backslashes * 2);
        builder.Append('"');
        return builder.ToString();
    }

    private static string QuoteDesktopArgument(string argument)
    {
        return "\"" + argument.Replace("\\", "\\\\", StringComparison.Ordinal)
            .Replace("\"", "\\\"", StringComparison.Ordinal)
            .Replace("$", "\\$", StringComparison.Ordinal)
            .Replace("`", "\\`", StringComparison.Ordinal) + "\"";
    }
}
