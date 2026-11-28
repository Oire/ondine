using Oire.Ondine.Services;
using WxKit;

namespace Oire.Ondine.Ui;

/// <summary>
/// Tells the user, in the main window, how a check for updates they asked for ended: "Ondine is up to date", or that
/// the check failed. Called from any thread, so it goes through <see cref="Application.Post"/>; with no main window
/// by then, nothing is shown.
/// </summary>
internal sealed class UpdateReporter(MainWindowHost host): IUpdateReporter {
    private readonly MainWindowHost _host = host ?? throw new ArgumentNullException(nameof(host));

    public void ReportUpToDate() => Post(static window => window.ShowUpToDate());

    public void ReportCheckFailed() => Post(static window => window.ShowUpdateCheckFailed());

    private void Post(Action<MainWindow> show) {
        try {
            Application.Post(() => {
                if (_host.Current is { } window) {
                    show(window);
                }
            });
        } catch (InvalidOperationException) {
            // No application is running any more.
        }
    }
}
