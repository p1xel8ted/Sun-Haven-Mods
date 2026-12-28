namespace UIScales;

public static class Utils
{
    internal static void UpdateZoomLevel()
    {
        if (!Plugin.ZoomAdjustments.Value) return;
        if (Plugin.ZoomKeyboardShortcutIncrease.Value.IsUp() || Plugin.ZoomKeyboardShortcutDecrease.Value.IsUp())
        {
            var zoomAdjustment = Plugin.ZoomKeyboardShortcutIncrease.Value.IsUp() ? 0.25f : -0.25f;
            Plugin.ZoomLevel.Value += zoomAdjustment;

            if (Plugin.Notifications.Value && NotificationStack.Instance is not null)
            {
                SingletonBehaviour<NotificationStack>.Instance.SendNotification("Zoom Level: " + Plugin.ZoomLevel.Value);
            }
        }
    }
}