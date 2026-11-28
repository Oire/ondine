namespace Oire.Ondine.Services;

/// <summary>
/// What a background event does: whether it's on at all (and so announced in the window when the window is in
/// front), and whether it shows a Windows notification and plays Ondine's sound for it.
/// </summary>
/// <param name="IsEnabled">Whether the event is turned on in Settings.</param>
/// <param name="ShowNotification">Whether a Windows notification is shown.</param>
/// <param name="PlaySound">Whether the event's sound plays.</param>
internal readonly record struct NotificationDecision(bool IsEnabled, bool ShowNotification, bool PlaySound);
