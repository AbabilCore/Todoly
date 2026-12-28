using Android;
using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.OS;
using Avalonia;
using Avalonia.Android;
using ReactiveUI.Avalonia;
using Todoly.Services;

namespace Todoly.Android;

[Activity(
    Label = "Todoly.Android",
    Theme = "@style/MyTheme.NoActionBar",
    Icon = "@drawable/icon",
    MainLauncher = true,
    ConfigurationChanges = ConfigChanges.Orientation | ConfigChanges.ScreenSize | ConfigChanges.UiMode)]
public class MainActivity : AvaloniaMainActivity
{
    private const int NotificationPermissionRequestCode = 1201;

    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);
        App.ReminderNotificationsChanged = SetReminderServiceEnabled;
        SetReminderServiceEnabled(StateStore.Load().ReminderNotifications);
    }

    public override void OnRequestPermissionsResult(int requestCode, string[] permissions, Permission[] grantResults)
    {
        base.OnRequestPermissionsResult(requestCode, permissions, grantResults);
        if (requestCode == NotificationPermissionRequestCode &&
            grantResults.Length > 0 && grantResults[0] == Permission.Granted &&
            StateStore.Load().ReminderNotifications)
            StartReminderService();
    }

    protected override void OnDestroy()
    {
        if (App.ReminderNotificationsChanged?.Target == this)
            App.ReminderNotificationsChanged = null;
        base.OnDestroy();
    }

    private void SetReminderServiceEnabled(bool enabled)
    {
        var intent = new Intent(this, typeof(ReminderService));
        if (!enabled)
        {
            StopService(intent);
            return;
        }

        if (Build.VERSION.SdkInt >= BuildVersionCodes.Tiramisu &&
            CheckSelfPermission("android.permission.POST_NOTIFICATIONS") != Permission.Granted)
        {
            RequestPermissions(new[] { "android.permission.POST_NOTIFICATIONS" }, NotificationPermissionRequestCode);
            return;
        }

        StartReminderService();
    }

    private void StartReminderService()
    {
        var intent = new Intent(this, typeof(ReminderService));
        if (Build.VERSION.SdkInt >= BuildVersionCodes.O)
            StartForegroundService(intent);
        else
            StartService(intent);
    }
}
