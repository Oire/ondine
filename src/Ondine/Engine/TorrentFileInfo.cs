namespace Oire.Ondine.Engine;

/// <summary>
/// What a torrent file holds, read without adding it, so the user can choose the files to download.
/// A file Ondine can't read gives <see cref="Reason"/> instead of an exception.
/// </summary>
internal sealed record TorrentFileInfo {
    /// <summary>The torrent's name; empty when the file couldn't be read.</summary>
    public string Name { get; init; } = "";

    /// <summary>The info hash in lower-case hexadecimal; empty when the file couldn't be read.</summary>
    public string InfoHash { get; init; } = "";

    public IReadOnlyList<TorrentFileEntry> Files { get; init; } = [];

    /// <summary>Why the file couldn't be read, in plain words, or null when it was.</summary>
    public string? Reason { get; init; }

    public bool IsValid => Reason is null;

    public static TorrentFileInfo Invalid(string reason) => new() { Reason = reason };
}
