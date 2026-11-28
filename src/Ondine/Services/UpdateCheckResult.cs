namespace Oire.Ondine.Services;

/// <summary>What a check for updates found: an update, none, or a failure.</summary>
/// <param name="Outcome">How the check ended.</param>
/// <param name="Update">The update offered, set only when <paramref name="Outcome"/> is Available.</param>
internal sealed record UpdateCheckResult(UpdateCheckOutcome Outcome, UpdateInfo? Update = null) {
    /// <summary>The check worked and found nothing newer.</summary>
    public static UpdateCheckResult UpToDate { get; } = new(UpdateCheckOutcome.UpToDate);

    /// <summary>The check didn't work.</summary>
    public static UpdateCheckResult Failed { get; } = new(UpdateCheckOutcome.Failed);

    /// <summary>The check found <paramref name="update"/>.</summary>
    public static UpdateCheckResult Available(UpdateInfo update) =>
        new(UpdateCheckOutcome.Available, update ?? throw new ArgumentNullException(nameof(update)));
}
