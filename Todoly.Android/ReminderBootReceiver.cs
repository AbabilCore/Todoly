using Android;
using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.OS;
using Todoly.Services;

namespace Todoly.Android;

[BroadcastReceiver(Name = "com.CompanyName.Todoly.ReminderBootReceiver", Enabled = true, Exported = true)]
[IntentFilter(new[] { Intent.ActionBootCompleted })]
public sealed class ReminderBootReceiver : BroadcastReceiver
{
    public override void OnReceive(Context? context, Intent? intent)
    {
        if (context is null || intent?.Action != Intent.ActionBootCompleted || !StateStore.Load().ReminderNotifications)
            return;

        if (Build.VERSION.SdkInt >= BuildVersionCodes.Tiramisu &&
            context.CheckSelfPermission(Manifest.Permission.PostNotifications) != Permission.Granted)
            return;

        var serviceIntent = new Intent(context, typeof(ReminderService));
        if (Build.VERSION.SdkInt >= BuildVersionCodes.O)
            context.StartForegroundService(serviceIntent);
        else
            context.StartService(serviceIntent);
    }
}
