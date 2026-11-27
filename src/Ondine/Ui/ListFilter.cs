namespace Oire.Ondine.Ui;

/// <summary>Which torrents the list shows (View, then Show).</summary>
internal enum ListFilter {
    All,
    Downloading,
    Seeding,
    Paused,
    WithErrors,
}
