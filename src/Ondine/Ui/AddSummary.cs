using Oire.Ondine.Engine;

namespace Oire.Ondine.Ui;

/// <summary>What came of adding a batch of torrents, as <see cref="TorrentAdder"/> reports it.</summary>
internal sealed record AddSummary {
    /// <summary>Nothing was added, refused or ignored.</summary>
    public static AddSummary Empty { get; } = new();

    /// <summary>The torrents added, in the order they came.</summary>
    public IReadOnlyList<AddResult> Added { get; init; } = [];

    /// <summary>The torrents that were already in the list.</summary>
    public IReadOnlyList<AddResult> AlreadyPresent { get; init; } = [];

    /// <summary>
    /// The torrents that couldn't be added, each with its reason: <see cref="AddOutcome.Invalid"/> or
    /// <see cref="AddOutcome.NotEnoughSpace"/>.
    /// </summary>
    public IReadOnlyList<AddResult> Refused { get; init; } = [];

    /// <summary>How many items were neither a magnet link nor a torrent file.</summary>
    public int Ignored { get; init; }

    /// <summary>How many torrents the user skipped with Cancel in the Add torrent dialog.</summary>
    public int Canceled { get; init; }

    /// <summary>The torrent to focus: the first one added, else the first that was already in the list.</summary>
    public string? FocusId =>
        Added.Count > 0 ? Added[0].Id : AlreadyPresent.Count > 0 ? AlreadyPresent[0].Id : null;

    /// <summary>Whether there's nothing to report.</summary>
    public bool IsEmpty =>
        Added.Count == 0 && AlreadyPresent.Count == 0 && Refused.Count == 0 && Ignored == 0 && Canceled == 0;
}
