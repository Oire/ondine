using Oire.Ondine.Ui;
using WxKit;

namespace Oire.Ondine.Tests.Ui;

/// <summary>An <see cref="INotificationSink"/> that records what it was asked to show.</summary>
internal sealed class FakeNotificationSink: INotificationSink {
    public List<(string Title, string Message, MessageIcon Icon)> Shown { get; } = [];

    public void Show(string title, string message, MessageIcon icon) => Shown.Add((title, message, icon));
}
