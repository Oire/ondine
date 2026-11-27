using WxKit;

namespace Oire.Ondine.Ui;

/// <summary>
/// Has screen readers speak in-window feedback on the user's own actions, through a window's
/// <see cref="LiveRegion"/>. It keeps the last message, so tests can check what would be said: without a UI
/// Automation client listening, nothing is.
/// </summary>
internal sealed class Announcer: IAnnouncer {
    private readonly LiveRegion _region;

    public Announcer(LiveRegion region) => _region = region ?? throw new ArgumentNullException(nameof(region));

    /// <summary>The last message announced, or null.</summary>
    public string? LastMessage { get; private set; }

    /// <summary>
    /// Announces <paramref name="message"/>. Pass <see cref="AnnouncementPriority.Medium"/> unless it has to cut
    /// off what's being said.
    /// </summary>
    public void Announce(string message, AnnouncementPriority priority) {
        ArgumentNullException.ThrowIfNull(message);
        LastMessage = message;

        // False only means no screen reader is listening.
        _ = _region.Announce(message, priority);
    }
}
