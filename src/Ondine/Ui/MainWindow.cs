using WxKit;
using App = Oire.Ondine.Utils.Constants.App;

namespace Oire.Ondine.Ui;

/// <summary>
/// Ondine's main window. For now an empty frame; the torrent list, the menu and the status bar
/// come in later tasks.
/// </summary>
internal sealed class MainWindow: Frame {
    /// <summary>The size the window first opens at, in device-independent pixels.</summary>
    private static readonly Size InitialSize = new(800, 500);

    public MainWindow() : base(null, App.Name) {
        // A panel gives the frame its standard background and keyboard navigation between the
        // controls later tasks put on it.
        _ = new Panel(this);
        Size = FromDip(InitialSize);
        Center();
    }

    /// <summary>
    /// Shows the window, restores it if it's minimized and brings it to the front, as when another copy of Ondine
    /// was started.
    /// </summary>
    public void BringToFront() {
        if (IsIconized) {
            Restore();
        }

        _ = Show();
        Raise();
    }
}
