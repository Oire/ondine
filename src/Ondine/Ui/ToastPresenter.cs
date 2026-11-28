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

    private static readonly ILogger Logger = Log.ForContext<ToastPresenter>();

    private readonly Queue<NotificationMessage> _shown = new();

    /// <summary>
    /// Has wxWidgets show toasts, under <see cref="App.AppUserModelId"/>, once at startup. A missing shortcut is
    /// made, pointing at the running exe, so <paramref name="shortcutPath"/> is the installer's own, in full.
    /// </summary>
    /// <returns>False when Windows can't show toasts; wxWidgets then shows balloons.</returns>
    public static bool UseToasts(string shortcutPath) {
        ArgumentNullException.ThrowIfNull(shortcutPath);
        var used = NotificationMessage.MswUseToasts(shortcutPath, App.AppUserModelId);
        if (!used) {
            Logger.Warning("Notifications: toasts aren't available with {Shortcut}", shortcutPath);
        }

        return used;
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
