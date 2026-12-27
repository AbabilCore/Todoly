# Local reminders and desktop tray

Todoly reminder alerts are local to the device. They do not use GCM, FCM, a cloud account, or a push-notification server.

- **Desktop:** Closing or minimizing the main window hides it in the system tray; choose **Open Todoly** to restore it or **Exit** to stop the app. While Todoly is running, task reminders are checked every 30 seconds and displayed in an in-app popup, including when the main window is hidden.
- **Android:** When task reminders are enabled, Todoly runs a foreground service and checks saved reminders once per minute. Alerts use Android's notification system. The service is started again after device reboot when notifications remain enabled.
- **Permission:** Android 13 and later require notification permission. If permission is declined, Todoly cannot display reminder alerts until permission is granted in Android settings.
- **Limits:** These are device-local reminders, not remote push. Android may delay background work under system or manufacturer battery restrictions. The service's persistent notification indicates that reminder monitoring is active.

The **Task reminders** setting starts or stops Android's service and enables or disables desktop reminder popups.
