namespace Oire.Ondine.Engine;

/// <summary>What <see cref="RunPlanner"/> decided: for every torrent, Run, Queued or Held.</summary>
internal sealed class RunPlan {
    private readonly Dictionary<string, RunDecision> _decisions = new(StringComparer.OrdinalIgnoreCase);

    /// <param name="decisions">Each torrent's Id and its decision, in the order the plan lists them.</param>
    public RunPlan(IEnumerable<KeyValuePair<string, RunDecision>> decisions) {
        ArgumentNullException.ThrowIfNull(decisions);
        var order = new List<string>();

        foreach (var (id, decision) in decisions) {
            if (_decisions.TryAdd(id, decision)) {
                order.Add(id);
            }
        }

        Order = order;
    }

    /// <summary>Every torrent planned: the held ones, then the downloads, then the seeds, each group in its order.</summary>
    public IReadOnlyList<string> Order { get; }

    /// <summary>The torrents that run, in their groups' order.</summary>
    public IReadOnlyList<string> Running => [.. Order.Where(id => _decisions[id] == RunDecision.Run)];

    /// <summary>The torrents that wait for a slot, in their groups' order.</summary>
    public IReadOnlyList<string> Queued => [.. Order.Where(id => _decisions[id] == RunDecision.Queued)];

    /// <summary>The decision for one torrent. One the plan doesn't know is held, so nothing starts it.</summary>
    public RunDecision DecisionFor(string id) =>
        _decisions.TryGetValue(id, out var decision) ? decision : RunDecision.Held;
}
