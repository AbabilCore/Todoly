using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Styling;
using Avalonia.Threading;
using Todoly.Services;
using Todoly.ViewModels;

namespace Todoly.Views;

public partial class MainWindow : Window
{
    private readonly TrayIcon _trayIcon;
    private readonly DispatcherTimer _reminderTimer;
    private readonly HashSet<string> _deliveredReminders = new(StringComparer.Ordinal);
    private bool _exitRequested;

    public MainWindow()
    {
        InitializeComponent();
        Icon = new WindowIcon(AssetLoader.Open(new Uri("avares://Todoly/Assets/todoly-icon.ico")));

        var menu = new NativeMenu();
        var openItem = new NativeMenuItem("Open Todoly");
        openItem.Click += (_, _) => ShowWindow();
        menu.Items.Add(openItem);
        menu.Items.Add(new NativeMenuItemSeparator());

        var exitItem = new NativeMenuItem("Exit");
        exitItem.Click += (_, _) =>
        {
            _exitRequested = true;
            Close();
        };
        menu.Items.Add(exitItem);

        _trayIcon = new TrayIcon
        {
            Icon = new WindowIcon(AssetLoader.Open(new Uri("avares://Todoly/Assets/todoly-icon.ico"))),
            ToolTipText = "Todoly",
            Menu = menu
        };
        _trayIcon.Clicked += (_, _) => ShowWindow();
        TrayIcon.SetIcons(Application.Current!, new TrayIcons { _trayIcon });

        Closing += OnClosing;
        ActualThemeVariantChanged += (_, _) => ApplyWindowChrome();
        Activated += (_, _) =>
        {
            if (DataContext is MainViewModel viewModel)
                viewModel.RefreshFromStore();
        };
        PropertyChanged += (_, e) =>
        {
            if (e.Property == Window.WindowStateProperty && WindowState == WindowState.Minimized &&
                DataContext is MainViewModel { MinimizeToTray: true })
                Hide();
        };
        _reminderTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(30) };
        _reminderTimer.Tick += (_, _) => CheckReminders();
        _reminderTimer.Start();
    }

    protected override void OnOpened(EventArgs e)
    {
        base.OnOpened(e);
        ApplyWindowChrome();
    }

    // Keep the native Windows title bar in sync with the app theme so light mode
    // does not show a dark caption bar (WinUI 3 style caption colors on Windows 11).
    private void ApplyWindowChrome()
    {
        if (!OperatingSystem.IsWindows())
            return;

        var handle = TryGetPlatformHandle()?.Handle ?? IntPtr.Zero;
        if (handle == IntPtr.Zero)
            return;

        var dark = ActualThemeVariant == ThemeVariant.Dark;
        var darkMode = dark ? 1 : 0;
        _ = DwmSetWindowAttribute(handle, DwmwaUseImmersiveDarkMode, ref darkMode, sizeof(int));

        if (OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000))
        {
            var captionColor = dark ? 0x00202020 : 0x00F3F3F3;
            var textColor = dark ? 0x00F3F3F3 : 0x001A1A1A;
            var borderColor = captionColor;
            _ = DwmSetWindowAttribute(handle, DwmwaCaptionColor, ref captionColor, sizeof(int));
            _ = DwmSetWindowAttribute(handle, DwmwaTextColor, ref textColor, sizeof(int));
            _ = DwmSetWindowAttribute(handle, DwmwaBorderColor, ref borderColor, sizeof(int));
            Win32Properties.SetWindowCornerPreference(this, Win32Properties.WindowCornerPreference.Round);
        }
    }

    private const int DwmwaUseImmersiveDarkMode = 20;
    private const int DwmwaBorderColor = 34;
    private const int DwmwaCaptionColor = 35;
    private const int DwmwaTextColor = 36;

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    private void OnClosing(object? sender, CancelEventArgs e)
    {
        if (_exitRequested)
        {
            _reminderTimer.Stop();
            return;
        }

        if (DataContext is MainViewModel { MinimizeToTray: true })
        {
            e.Cancel = true;
            Hide();
            return;
        }

        _reminderTimer.Stop();
    }

    private void ShowWindow()
    {
        WindowState = WindowState.Normal;
        Show();
        Activate();
    }

    private void CheckReminders()
    {
        var state = StateStore.Load();
        if (!state.ReminderNotifications)
            return;

        var now = DateTime.Now;
        foreach (var task in state.Tasks)
        {
            if (task.IsCompleted || task.Reminder is not DateTime reminder || reminder > now)
                continue;

            var key = task.Id + ":" + reminder.Ticks;
            if (_deliveredReminders.Add(key))
                ShowReminderNotification(task.Title);
        }
    }

    private void ShowReminderNotification(string taskTitle)
    {
        var popup = new Window
        {
            Title = "Todoly reminder",
            Width = 360,
            Height = 108,
            CanResize = false,
            ShowInTaskbar = false,
            Topmost = true,
            WindowDecorations = Avalonia.Controls.WindowDecorations.None,
            WindowStartupLocation = WindowStartupLocation.CenterScreen,
            Content = new Border
            {
                CornerRadius = new CornerRadius(8),
                Background = new SolidColorBrush(Color.Parse("#2B2B2B")),
                Padding = new Thickness(18),
                Child = new StackPanel
                {
                    Spacing = 6,
                    Children =
                    {
                        new TextBlock { Text = "Todoly reminder", FontSize = 14, FontWeight = FontWeight.SemiBold, Foreground = Brushes.White },
                        new TextBlock { Text = string.IsNullOrWhiteSpace(taskTitle) ? "A task reminder is due." : taskTitle, FontSize = 13, TextWrapping = TextWrapping.Wrap, Foreground = Brushes.White }
                    }
                }
            }
        };
        popup.PointerPressed += (_, _) =>
        {
            popup.Close();
            ShowWindow();
        };
        popup.Show();

        var closeTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(8) };
        closeTimer.Tick += (_, _) =>
        {
            closeTimer.Stop();
            popup.Close();
        };
        popup.Closed += (_, _) => closeTimer.Stop();
        closeTimer.Start();
    }
}
