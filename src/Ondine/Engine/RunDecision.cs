namespace Oire.Ondine.Engine;

/// <summary>What <see cref="RunPlanner"/> decided for one torrent.</summary>
internal enum RunDecision {
    /// <summary>It runs: nothing holds it, and its group has a slot for it.</summary>
    Run,

    /// <summary>Nothing holds it, but its group is full: it waits, stopped, and shows Queued.</summary>
    Queued,

    /// <summary>A hold or an error keeps it stopped; it doesn't count against a limit.</summary>
    Held,
}
