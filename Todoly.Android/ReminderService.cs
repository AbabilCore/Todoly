using System;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Android.App;
using Android.Content;
using Android.OS;
using Android.Util;
using Todoly.Services;

namespace Todoly.Android;

[Service(Name = "com.moheshwar.Todoly.ReminderService", Enabled = true, Exported = false)]
public sealed class ReminderService : Service
{
    private const string ChannelId = "task-reminders";
    private const string PreferencesName = "reminder-notifications";
    private const int ForegroundNotificationId = 4100;
    private CancellationTokenSource? _monitoring;

    public override void OnCreate()
    {
        base.OnCreate();
        CreateNotificationChannel();
    }

    public override StartCommandResult OnStartCommand(Intent? intent, StartCommandFlags flags, int startId)
    {
        StartForeground(ForegroundNotificationId, BuildForegroundNotification());
        _monitoring?.Cancel();
        _monitoring?.Dispose();
        var monitoring = new CancellationTokenSource();
        _monitoring = monitoring;
        _ = Task.Run(() => MonitorRemindersAsync(monitoring.Token));
        return StartCommandResult.Sticky;
    }

    public override IBinder? OnBind(Intent? intent) => null;

    public override void OnDestroy()
    {
        _monitoring?.Cancel();
        _monitoring?.Dispose();
        _monitoring = null;
        base.OnDestroy();
    }

    private async Task MonitorRemindersAsync(CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            try
            {
                var state = StateStore.Load();
                if (!state.ReminderNotifications)
                {
                    StopSelf();
                    return;
                }

                var preferences = GetSharedPreferences(PreferencesName, FileCreationMode.Private)!;
                var notificationManager = (NotificationManager)GetSystemService(NotificationService)!;
                foreach (var task in state.Tasks)
                {
                    if (task.IsCompleted || task.Reminder is not DateTime reminder || reminder > DateTime.Now)
                        continue;

                    var key = "reminder:" + task.Id;
                    if (preferences.GetLong(key, 0) == reminder.Ticks)
                        continue;

                    var launchIntent = new Intent(this, typeof(MainActivity));
                    var pendingIntent = PendingIntent.GetActivity(
                        this,
                        StableNotificationId(task.Id),
                        launchIntent,
                        PendingIntentFlags.UpdateCurrent | PendingIntentFlags.Immutable)
                        ?? throw new InvalidOperationException("Unable to create the task reminder action.");
                    var notification = BuildNotification("Task reminder", task.Title, pendingIntent);
                    notificationManager.Notify(StableNotificationId(task.Id), notification);
                    preferences.Edit()!.PutLong(key, reminder.Ticks)!.Apply();
                }
            }
            catch (System.OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception exception)
            {
                Log.Error(nameof(ReminderService), $"Unable to check task reminders: {exception}");
            }

            try
            {
                await Task.Delay(TimeSpan.FromMinutes(1), cancellationToken).ConfigureAwait(false);
            }
            catch (System.OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                break;
            }
        }
    }

    private Notification BuildForegroundNotification()
    {
        var launchIntent = new Intent(this, typeof(MainActivity));
        var pendingIntent = PendingIntent.GetActivity(
            this,
            ForegroundNotificationId,
            launchIntent,
            PendingIntentFlags.UpdateCurrent | PendingIntentFlags.Immutable)
            ?? throw new InvalidOperationException("Unable to create the reminder service action.");
        return CreateNotificationBuilder()
            .SetContentTitle("Todoly reminders are active")
            .SetContentText("Task reminders are checked on this device.")
            .SetSmallIcon(global::Android.Resource.Drawable.IcDialogInfo)
            .SetContentIntent(pendingIntent)
            .SetOngoing(true)
            .SetAutoCancel(false)
            .Build();
    }

    private Notification BuildNotification(string title, string taskTitle, PendingIntent pendingIntent) =>
        CreateNotificationBuilder()
            .SetContentTitle(title)
            .SetContentText(string.IsNullOrWhiteSpace(taskTitle) ? "A task reminder is due." : taskTitle)
            .SetSmallIcon(global::Android.Resource.Drawable.IcDialogInfo)
            .SetContentIntent(pendingIntent)
            .SetAutoCancel(true)
            .Build();

    private Notification.Builder CreateNotificationBuilder()
    {
        if (Build.VERSION.SdkInt >= BuildVersionCodes.O)
            return new Notification.Builder(this, ChannelId);

#pragma warning disable CA1422 // Android versions before API 26 require the legacy constructor.
        return new Notification.Builder(this);
#pragma warning restore CA1422
    }

    private void CreateNotificationChannel()
    {
        if (Build.VERSION.SdkInt < BuildVersionCodes.O)
            return;

        var channel = new NotificationChannel(ChannelId, "Task reminders", NotificationImportance.High)
        {
            Description = "Alerts for task reminders set in Todoly."
        };
        var manager = (NotificationManager)GetSystemService(NotificationService)!;
        manager.CreateNotificationChannel(channel);
    }

    private static int StableNotificationId(string taskId)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(taskId));
        return BitConverter.ToInt32(hash, 0) & int.MaxValue;
    }
}
