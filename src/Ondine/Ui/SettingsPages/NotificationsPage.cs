using Oire.Ondine.Services.Configuration;
using WxKit;
using static WxKit.Gettext;

namespace Oire.Ondine.Ui.SettingsPages;

/// <summary>
/// The Notifications page of Settings: which background events Ondine tells about, whether it shows Windows
/// notifications for them, and whether it plays its own sounds.
/// </summary>
internal sealed class NotificationsPage: Panel {
    /// <param name="parent">The dialog's notebook.</param>
    /// <param name="settings">The Notifications settings to show.</param>
    public NotificationsPage(Window parent, NotificationSettings settings) : base(parent) {
        ArgumentNullException.ThrowIfNull(settings);
        var column = new BoxSizer(Orientation.Vertical);

        // The check boxes are in a group, which screen readers name as they enter it.
        var events = new StaticBoxSizer(Orientation.Vertical, this, _("Tell me when"));
        var box = events.StaticBox ?? (Window)this;
        Finished = AddEvent(events, box, _("A download &finishes"), settings.Finished);
        VpnLost = AddEvent(events, box, _("The &VPN connection is lost"), settings.VpnLost);
        VpnBack = AddEvent(events, box, _("The VPN connection is &back"), settings.VpnBack);
        Errors = AddEvent(events, box, _("A torrent stops with an &error"), settings.Errors);
        Metered = AddEvent(events, box, _("Torrents &pause on a metered network"), settings.Metered);
        PageLayout.Add(column, this, events);

        Toasts = PageLayout.CheckBox(this, _("Show Windows &notifications"), settings.Toasts);
        PageLayout.Add(column, Toasts);
        Sounds = PageLayout.CheckBox(this, _("Play Ondine's &sounds"), settings.Sounds);
        PageLayout.Add(column, Sounds);
        PageLayout.Add(column, PageLayout.Note(this, _(
            "Windows also plays its own sound with each notification. To turn it off for Ondine, open Windows "
            + "Settings, then System, then Notifications, then Ondine, and turn off \"Play a sound when a "
            + "notification arrives\".")));

        PageLayout.Finish(this, column);
    }

    internal CheckBox Finished { get; }

    internal CheckBox VpnLost { get; }

    internal CheckBox VpnBack { get; }

    internal CheckBox Errors { get; }

    internal CheckBox Metered { get; }

    internal CheckBox Toasts { get; }

    internal CheckBox Sounds { get; }

    /// <summary><paramref name="settings"/> with the page's values.</summary>
    public NotificationSettings WriteTo(NotificationSettings settings) {
        ArgumentNullException.ThrowIfNull(settings);
        return settings with {
            Finished = Finished.IsChecked,
            VpnLost = VpnLost.IsChecked,
            VpnBack = VpnBack.IsChecked,
            Errors = Errors.IsChecked,
            Metered = Metered.IsChecked,
            Toasts = Toasts.IsChecked,
            Sounds = Sounds.IsChecked,
        };
    }

    private static CheckBox AddEvent(StaticBoxSizer group, Window box, string label, bool isChecked) {
        var check = PageLayout.CheckBox(box, label, isChecked);
        group.Add(check, SizerFlags.Default.Border(Direction.All, PageLayout.Gap(box)));
        return check;
    }
}
