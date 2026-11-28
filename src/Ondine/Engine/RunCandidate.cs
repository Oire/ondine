namespace Oire.Ondine.Engine;

/// <summary>One torrent as <see cref="RunPlanner"/> sees it.</summary>
/// <param name="Id">The torrent's Id.</param>
/// <param name="Holds">What keeps it from running.</param>
/// <param name="IsComplete">
/// Whether every wanted file is downloaded: complete torrents are seeds, the others downloads.
/// </param>
/// <param name="AddedOrder">Its place in the order torrents were added; lower comes first.</param>
/// <param name="ResumedOrder">
/// When the user last resumed it by hand, as a number that grows with each resume, or null when they didn't:
/// the most recently resumed comes first in its group.
/// </param>
/// <param name="HasFailed">Whether MonoTorrent stopped it with an error; it's held like a torrent with a hold.</param>
internal sealed record RunCandidate(
    string Id,
    TorrentHolds Holds,
    bool IsComplete,
    int AddedOrder,
    long? ResumedOrder = null,
    bool HasFailed = false
);
