namespace Oire.Ondine.Ui;

/// <summary>
/// Owns the current <see cref="MainWindow"/>. Everything outside the window that needs it (the single-instance
/// activation, and later the notifier, the tray and the hotkey) asks for <see cref="Current"/> instead of keeping
/// a reference, so the window can be rebuilt for a language change.
/// </summary>
internal sealed class MainWindowHost {
    private readonly Func<MainWindow> _create;
    private MainWindow? _current;

    /// <param name="create">Makes a new main window, with the services it needs.</param>
    public MainWindowHost(Func<MainWindow> create) =>
        _create = create ?? throw new ArgumentNullException(nameof(create));

    /// <summary>The main window, or null before <see cref="Create"/> and once it's gone.</summary>
    public MainWindow? Current => _current is { IsDestroyed: false, IsBeingDeleted: false } ? _current : null;

    /// <summary>Makes the main window, not shown yet.</summary>
    /// <exception cref="InvalidOperationException">There already is one.</exception>
    public MainWindow Create() {
        if (Current is not null) {
            throw new InvalidOperationException("The main window already exists; rebuild it instead.");
        }

        _current = _create();
        return _current;
    }

    /// <summary>
    /// Replaces the main window with a new one, made now (in the interface language now in force): in the same
    /// place and size, shown if the old one was, with the focus on the same torrent. The old one removes its
    /// handlers and is destroyed.
    /// </summary>
    public MainWindow Rebuild() {
        var old = Current;
        var next = _create();

        if (old is not null) {
            if (!old.IsMaximized && !old.IsIconized) {
                next.Position = old.Position;
                next.Size = old.Size;
            }

            if (old.TorrentList.Model.FocusedId is { } focused) {
                next.TorrentList.FocusTorrent(focused);
            }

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
}
