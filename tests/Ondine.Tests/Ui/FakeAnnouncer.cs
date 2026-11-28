using Oire.Ondine.Ui;
using WxKit;

namespace Oire.Ondine.Tests.Ui;

/// <summary>An <see cref="IAnnouncer"/> that records what it was asked to announce, and how urgently.</summary>
internal sealed class FakeAnnouncer: IAnnouncer {
    public List<(string Message, AnnouncementPriority Priority)> Announced { get; } = [];

    public void Announce(string message, AnnouncementPriority priority) => Announced.Add((message, priority));
}
