using Oire.Ondine.Engine;

namespace Oire.Ondine.Services.Configuration;

/// <summary>
/// When a finished torrent stops seeding. The ratio and the hours are kept whichever <see cref="Kind"/> is
/// chosen, so choosing that goal again finds the last values.
/// </summary>
internal sealed record SeedingGoalSettings {
    /// <summary>The lowest and highest ratio a torrent can stop at.</summary>
    public const double MinimumRatio = 0.1;

    /// <inheritdoc cref="MinimumRatio"/>
    public const double MaximumRatio = 100;

    /// <summary>The fewest and most hours a torrent can seed for.</summary>
    public const double MinimumHours = 1;

    /// <inheritdoc cref="MinimumHours"/>
    public const double MaximumHours = 10_000;

    public SeedingGoalKind Kind { get; set; } = SeedingGoalKind.Never;

    /// <summary>The ratio a torrent stops at, for <see cref="SeedingGoalKind.Ratio"/>.</summary>
    public double Ratio { get; set; } = 2.0;

    /// <summary>How many hours a torrent seeds, for <see cref="SeedingGoalKind.SeedingTime"/>.</summary>
    public double Hours { get; set; } = 24;
}
