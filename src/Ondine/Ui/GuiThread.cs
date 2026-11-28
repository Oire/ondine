using WxKit;

namespace Oire.Ondine.Ui;

/// <summary>
/// Puts work on the GUI thread from any thread, the one path every <c>Ui/</c> handler of an <c>Engine/</c> or
/// <c>KillSwitch/</c> event takes before it touches a wxKit object.
/// </summary>
internal static class GuiThread {
    /// <summary>
    /// Runs <paramref name="action"/> on the GUI thread, unless <paramref name="isAlive"/> says by then that what it
    /// would update is gone. Once the event loop has ended there's nothing to update, and the action is dropped.
    /// </summary>
    public static void Post(Action action, Func<bool>? isAlive = null) {
        ArgumentNullException.ThrowIfNull(action);

        try {
            Application.Post(() => {
                if (isAlive is null || isAlive()) {
                    action();
                }
            });
        } catch (InvalidOperationException) {
            // No application is running any more.
        }
    }
}
