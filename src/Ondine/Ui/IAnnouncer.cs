using WxKit;

namespace Oire.Ondine.Ui;

/// <summary>Has screen readers speak a message in a window; what the notifier uses, and what tests fake.</summary>
internal interface IAnnouncer {
    /// <summary>
    /// Announces <paramref name="message"/>. Pass <see cref="AnnouncementPriority.Medium"/> unless it has to cut
    /// off what's being said.
    /// </summary>
    void Announce(string message, AnnouncementPriority priority);
}
