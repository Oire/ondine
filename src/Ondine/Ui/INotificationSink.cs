using WxKit;

namespace Oire.Ondine.Ui;

/// <summary>Shows Windows notifications; what the notifier uses, and what tests fake.</summary>
internal interface INotificationSink {
    /// <summary>Shows a notification with <paramref name="title"/> on its first line and <paramref name="message"/>.</summary>
    /// <param name="title">The first line, in bold.</param>
    /// <param name="message">What happened, in a sentence or two.</param>
    /// <param name="icon">Information, a warning or an error.</param>
    void Show(string title, string message, MessageIcon icon);
}
