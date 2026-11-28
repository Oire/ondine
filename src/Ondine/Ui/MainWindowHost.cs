namespace Oire.Ondine.Ui;

/// <summary>
/// Owns the current <see cref="MainWindow"/>. Everything outside the window that needs it (the single-instance
/// activation, the notifier, the tray and the hotkey) asks for <see cref="Current"/> instead of keeping a
/// reference, so the window can be rebuilt for a language change.
/// </summary>
internal sealed class MainWindowHost {
    private readonly Func<MainWindow> _create;
    private MainWindow? _current;

    /// <param name="create">Makes a new main window, with the services it needs.</param>
    public MainWindowHost(Func<MainWindow> create) =>
        _create = create ?? throw new ArgumentNullException(nameof(create));

    /// <summary>
    /// Raised when the main window really closes, and Ondine with it; not when it's hidden in the tray or rebuilt.
    /// Whatever keeps the application running (the tray icon) goes then.
    /// </summary>
    public event EventHandler? Exiting;

    /// <summary>The main window, or null before <see cref="Create"/> and once it's gone.</summary>
    public MainWindow? Current => _current is { IsDestroyed: false, IsBeingDeleted: false } ? _current : null;

    /// <summary>
    /// Whether closing the main window hides it in the tray instead, asked each time; every window the host makes
    /// asks it. The tray icon sets it.
    /// </summary>
    public Func<bool> HideOnClose { get; set; } = static () => false;

    /// <summary>Makes the main window, not shown yet.</summary>
    /// <exception cref="InvalidOperationException">There already is one.</exception>
    public MainWindow Create() {
        if (Current is not null) {
            throw new InvalidOperationException("The main window already exists; rebuild it instead.");
        }

        _current = Make();
        return _current;
    }

    /// <summary>
    /// Replaces the main window with a new one, made now (in the interface language now in force): in the same
    /// place and size, shown if the old one was, with the focus and the selection on the same torrents. The old one
    /// removes its handlers and is destroyed.
    /// </summary>
    public MainWindow Rebuild() {
        var old = Current;
        var next = Make();

        if (old is not null) {
            if (!old.IsMaximized && !old.IsIconized) {
                next.Position = old.Position;
                next.Size = old.Size;
            }

            // The sort and the filter are in the settings, which the new window reads; the focus and the selection
            // follow the same torrents.
            var focused = old.TorrentList.FocusedTorrent?.Id ?? old.TorrentList.Model.FocusedId;
            next.TorrentList.Choose(focused, old.TorrentList.SelectedTorrents.Select(static torrent => torrent.Id));

            if (old.IsMaximized) {
                next.Maximize();
            }

            if (old.IsIconized) {
                next.Iconize();
            }

            if (old.IsShown) {
                _ = next.Show();
            }
        }

        // The new window is in place before the old one goes, so the application never runs out of windows.
        _current = next;
        old?.Dispose();
        return next;
    }

    private MainWindow Make() {
        var window = _create();
        window.HideOnClose = () => HideOnClose();
        window.Exiting += (_, _) => {
            if (ReferenceEquals(window, _current)) {
                Exiting?.Invoke(this, EventArgs.Empty);
            }
        };

        return window;
    }
}
