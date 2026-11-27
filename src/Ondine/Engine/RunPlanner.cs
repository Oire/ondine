namespace Oire.Ondine.Engine;

/// <summary>
/// Decides which torrents run and which wait as Queued, from every torrent's holds and the active-torrent
/// limits. MonoTorrent has no queue, so this is Ondine's: <see cref="TorrentService"/> runs it after every
/// change and starts and stops torrents to match, so the reasons for stopping one never contradict each other.
/// </summary>
/// <remarks>
/// <para>
/// A torrent with any hold, or one MonoTorrent stopped with an error, is held, and never counts against a limit.
/// </para>
/// <para>
/// The others are split into downloads (incomplete) and seeds (complete). Each group runs in its order up to its
/// limit, and the rest are Queued. The order is the added order, except that a torrent the user resumed by hand
/// comes first, the most recently resumed before the others: so resuming a queued torrent starts it, and the
/// last one of its group to start is queued instead.
/// </para>
/// <para>Pure logic, with no engine, so every rule can be tested.</para>
/// </remarks>
internal static class RunPlanner {
    /// <summary>The plan for <paramref name="torrents"/> under <paramref name="limits"/>.</summary>
    public static RunPlan Plan(IEnumerable<RunCandidate> torrents, RunLimits limits) {
        ArgumentNullException.ThrowIfNull(torrents);
        ArgumentNullException.ThrowIfNull(limits);
        var decisions = new List<KeyValuePair<string, RunDecision>>();
        var free = new List<RunCandidate>();

        foreach (var torrent in torrents) {
            if (torrent.Holds != TorrentHolds.None || torrent.HasFailed) {
                decisions.Add(new(torrent.Id, RunDecision.Held));
            } else {
                free.Add(torrent);
            }
        }

        Assign(free.Where(torrent => !torrent.IsComplete), limits.MaximumActiveDownloads, decisions);
        Assign(free.Where(torrent => torrent.IsComplete), limits.MaximumActiveSeeds, decisions);
        return new RunPlan(decisions);
    }

    /// <summary>Lets the first <paramref name="limit"/> of one group run, in its order, and queues the rest.</summary>
    private static void Assign(
        IEnumerable<RunCandidate> group,
        int limit,
        List<KeyValuePair<string, RunDecision>> decisions
    ) {
        var running = 0;
        var ordered = group
            .OrderByDescending(torrent => torrent.ResumedOrder.HasValue)
            .ThenByDescending(torrent => torrent.ResumedOrder ?? 0)
            .ThenBy(torrent => torrent.AddedOrder);

        foreach (var torrent in ordered) {
            if (limit <= 0 || running < limit) {
                decisions.Add(new(torrent.Id, RunDecision.Run));
                running++;
            } else {
                decisions.Add(new(torrent.Id, RunDecision.Queued));
            }
        }
    }
}
