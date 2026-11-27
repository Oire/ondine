namespace Oire.Ondine.Engine;

/// <summary>
/// When a finished torrent stops seeding: at a ratio, after a seeding time, or never (the default). Both are
/// measured on the cumulative totals, over every session.
/// </summary>
internal sealed record SeedingGoal {
    /// <summary>Seed until the user pauses or removes the torrent.</summary>
    public static SeedingGoal Never { get; } = new();

    public SeedingGoalKind Kind { get; init; } = SeedingGoalKind.Never;

    /// <summary>The ratio a torrent stops at, for <see cref="SeedingGoalKind.Ratio"/>.</summary>
    public double Ratio { get; init; } = 2.0;

    /// <summary>How long a torrent seeds before it stops, for <see cref="SeedingGoalKind.SeedingTime"/>.</summary>
    public TimeSpan SeedingTime { get; init; } = TimeSpan.FromHours(24);

    /// <summary>Stop at <paramref name="ratio"/>.</summary>
    public static SeedingGoal AtRatio(double ratio) => new() { Kind = SeedingGoalKind.Ratio, Ratio = ratio };

    /// <summary>Stop after seeding for <paramref name="seedingTime"/>.</summary>
    public static SeedingGoal After(TimeSpan seedingTime) =>
        new() { Kind = SeedingGoalKind.SeedingTime, SeedingTime = seedingTime };

    /// <summary>
    /// Whether a torrent with this <paramref name="ratio"/> and <paramref name="seedingTime"/>, both cumulative,
    /// has reached the goal. Reaching the value exactly counts.
    /// </summary>
    public bool IsReachedBy(double ratio, TimeSpan seedingTime) => Kind switch {
        SeedingGoalKind.Ratio => ratio >= Ratio,
        SeedingGoalKind.SeedingTime => seedingTime >= SeedingTime,
        _ => false,
    };
}
