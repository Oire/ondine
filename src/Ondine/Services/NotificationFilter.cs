using Oire.Ondine.Services.Configuration;

namespace Oire.Ondine.Services;

/// <summary>
/// Decides, from the Notifications settings, what each background event does. Notifications and sounds are
/// separate: with notifications off and sounds on, the sound still plays; with an event turned off, neither
/// happens. Feedback on the user's own actions never comes here: it's announced in the window.
/// </summary>
internal static class NotificationFilter {
    /// <summary>What <paramref name="kind"/> does with <paramref name="settings"/>.</summary>
    public static NotificationDecision Decide(NotificationSettings settings, SoundEvent kind) {
        ArgumentNullException.ThrowIfNull(settings);

        var enabled = kind switch {
            SoundEvent.Finished => settings.Finished,
            SoundEvent.VpnLost => settings.VpnLost,
            SoundEvent.VpnBack => settings.VpnBack,
            SoundEvent.Error => settings.Errors,
            SoundEvent.Metered => settings.Metered,
            _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Not a background event."),
        };

        return new NotificationDecision(enabled, enabled && settings.Toasts, enabled && settings.Sounds);
    }
}
