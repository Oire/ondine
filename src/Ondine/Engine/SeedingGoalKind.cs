namespace Oire.Ondine.Engine;

/// <summary>When a finished torrent stops seeding.</summary>
internal enum SeedingGoalKind {
    /// <summary>It seeds for as long as Ondine runs, until the user pauses or removes it.</summary>
    Never,

    /// <summary>It stops once its ratio reaches <see cref="SeedingGoal.Ratio"/>.</summary>
    Ratio,

    /// <summary>It stops once it has seeded for <see cref="SeedingGoal.SeedingTime"/>.</summary>
    SeedingTime,
}
