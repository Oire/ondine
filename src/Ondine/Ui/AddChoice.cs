namespace Oire.Ondine.Ui;

/// <summary>What the user chose in the Add torrent dialog.</summary>
/// <param name="Folder">The folder to save in.</param>
/// <param name="SkippedFiles">The indexes of the files not to download, or null to download them all.</param>
internal sealed record AddChoice(string Folder, IReadOnlySet<int>? SkippedFiles = null);
