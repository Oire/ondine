namespace Oire.Ondine.Ui;

/// <summary>What Torrent, then Pause or resume (Ctrl+P) does with the selected torrents.</summary>
internal enum ToggleAction {
    /// <summary>At least one of them runs, or is about to: pause them all.</summary>
    Pause,

    /// <summary>None of them runs: resume them all.</summary>
    Resume,
}
