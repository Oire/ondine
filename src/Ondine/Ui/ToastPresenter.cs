using Serilog;
using WxKit;
using App = Oire.Ondine.Utils.Constants.App;

namespace Oire.Ondine.Ui;

/// <summary>
/// Shows Windows toasts through wxKit's <see cref="NotificationMessage"/>. wxWidgets doesn't free notifications
/// itself, so the last few are kept, the older ones freed, and the rest freed with the sink; freeing a toast
/// leaves it in the notification center.
/// </summary>
internal sealed class ToastPresenter: INotificationSink, IDisposable {
    /// <summary>How many notifications are kept before the oldest is freed.</summary>
    private const int Kept = 10;

    /// <summary>The name of the shortcut wxWidgets makes for itself, in the data folder.</summary>
    internal const string OwnShortcutName = "notifications.lnk";

    private static readonly ILogger Logger = Log.ForContext<ToastPresenter>();

    private readonly Queue<NotificationMessage> _shown = new();

    /// <summary>
    /// Has wxWidgets show toasts, under <see cref="App.AppUserModelId"/>, once at startup.
    /// </summary>
    /// <param name="shortcutPath">The Start menu shortcut (<see cref="Services.ToastShortcut"/>), in full.</param>
    /// <param name="dataFolder">Ondine's data folder; a shortcut is in it while this runs.</param>
    /// <returns>False when Windows can't show toasts; wxWidgets then shows balloons.</returns>
    /// <remarks>
    /// wxWidgets refuses the installer's shortcut: Inno Setup writes the AppUserModelID in it as a <c>VT_BSTR</c>,
    /// and wxWidgets reads only a <c>VT_LPWSTR</c>, takes the ID for missing and can't write it
    /// (https://github.com/wxWidgets/wxWidgets/issues/27619). Windows reads both, and finds the ID in the installer's
    /// shortcut by itself; wxWidgets only checks the file it's given. So it gets the path of a missing one in the
    /// data folder, which it makes, and which is deleted at once. Without a Start menu shortcut Windows doesn't know
    /// the ID and might show nothing at all, so wxWidgets gets the real path then: it makes the shortcut when its
    /// folder is there, and otherwise shows balloons.
    /// </remarks>
    public static bool UseToasts(string shortcutPath, string dataFolder) {
        ArgumentNullException.ThrowIfNull(shortcutPath);
        ArgumentNullException.ThrowIfNull(dataFolder);

        bool used;
        if (File.Exists(shortcutPath)) {
            var own = Path.Combine(dataFolder, OwnShortcutName);

            // One left by an Ondine that ended meanwhile, maybe half written.
            DeleteOwnShortcut(own);
            used = NotificationMessage.MswUseToasts(own, App.AppUserModelId);
            DeleteOwnShortcut(own);
        } else {
            used = NotificationMessage.MswUseToasts(shortcutPath, App.AppUserModelId);
        }

        if (!used) {
            Logger.Warning("Notifications: toasts aren't available with {Shortcut}", shortcutPath);
        }

        return used;
    }

    /// <summary>Deletes the shortcut made for wxWidgets, if it's there; one that can't be deleted is only logged.</summary>
    private static void DeleteOwnShortcut(string path) {
        try {
            File.Delete(path);
        } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) {
            Logger.Warning(ex, "Notifications: {Shortcut} couldn't be deleted", path);
        }
    }

    public void Show(string title, string message, MessageIcon icon) {
        var notification = new NotificationMessage(title, message, icon: icon);
        if (!notification.Show()) {
            Logger.Warning("Notifications: \"{Title}\" couldn't be shown", title);
        }

        _shown.Enqueue(notification);
        while (_shown.Count > Kept) {
            _shown.Dequeue().Dispose();
        }
    }

    /// <summary>Frees the notifications kept; on the GUI thread, before the event loop ends.</summary>
    public void Dispose() {
        while (_shown.TryDequeue(out var notification)) {
            notification.Dispose();
        }
    }
}
