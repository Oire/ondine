using Oire.Ondine.KillSwitch;
using Oire.Ondine.Services.Configuration;
using Oire.Ondine.Ui.SettingsPages;
using WxKit;
using static WxKit.Gettext;

namespace Oire.Ondine.Ui;

/// <summary>
/// Settings, after wxKit's Settings sample: four pages (General, Connection, VPN protection, Notifications) in a
/// notebook, with OK, Cancel and Apply. The pages show a copy of the settings, and nothing is put in force until
/// OK or Apply, which check every page first: a field out of range keeps the dialog open, says what it takes, and
/// gets the focus. Cancel, or Escape, closes it and changes nothing more.
/// </summary>
/// <remarks>
/// A new interface language takes a new main window, and this dialog belongs to the old one, so OK or Apply with a
/// new language closes the dialog; <see cref="LanguageChanged"/> tells the main window to rebuild itself then.
/// </remarks>
internal sealed class SettingsDialog: Dialog {
    private readonly AppSettings _original;
    private bool _applying;

    /// <param name="parent">The main window.</param>
    /// <param name="settings">The settings to show.</param>
    /// <param name="killSwitch">The kill switch, for its state on the VPN protection page.</param>
    /// <param name="adapters">Reads the network adapters there are now.</param>
    /// <param name="page">The page to open on.</param>
    public SettingsDialog(Window parent, AppSettings settings, IKillSwitchState killSwitch,
        Func<IReadOnlyList<AdapterInfo>> adapters, SettingsPage page = SettingsPage.General)
        : base(parent, _("Settings"), style: DialogStyle.Default | DialogStyle.ResizeBorder) {
        _original = settings ?? throw new ArgumentNullException(nameof(settings));

        // Made first, so it isn't the label before any control.
        Announcer = new Announcer(new LiveRegion(this));

        var gap = FromDip(8);
        Pages = new Notebook(this);
        General = new GeneralPage(Pages, settings.General, Announcer);
        Pages.AddPage(General, _("General"));
        Connection = new ConnectionPage(Pages, settings.Connection);
        Pages.AddPage(Connection, _("Connection"));
        Vpn = new VpnPage(Pages, settings.Vpn, killSwitch, adapters, Announcer);
        Pages.AddPage(Vpn, _("VPN protection"));
        Notifications = new NotificationsPage(Pages, settings.Notifications);
        Pages.AddPage(Notifications, _("Notifications"));

        // OK, Cancel and Apply, in the order and with the labels Windows uses, which wxWidgets translates itself.
        var buttons = new StdDialogButtonSizer();
        OkButton = new Button(this, id: StandardId.Ok);
        OkButton.Click += async (_, _) => await AcceptAsync().ConfigureAwait(true);
        CancelButton = new Button(this, id: StandardId.Cancel);
        ApplyButton = new Button(this, id: StandardId.Apply);
        ApplyButton.Click += async (_, _) => await ApplyAsync().ConfigureAwait(true);
        buttons.AddButton(OkButton);
        buttons.AddButton(CancelButton);
        buttons.AddButton(ApplyButton);
        buttons.Realize();
        OkButton.SetDefault();
        EscapeId = StandardId.Cancel;

        var sizer = new BoxSizer(Orientation.Vertical);
        sizer.Add(Pages, new SizerFlags(1).Expand().Border(Direction.All, gap));
        sizer.Add(buttons, SizerFlags.Default.Expand().Border(Direction.Left | Direction.Right | Direction.Bottom, gap));
        Sizer = sizer;
        Fit();
        MinSize = Size;
        CenterOnParent();

        Pages.SelectedIndex = (int)page;
        FirstField(page).SetFocus();
    }

    /// <summary>The four pages' notebook.</summary>
    internal Notebook Pages { get; }

    internal GeneralPage General { get; }

    internal ConnectionPage Connection { get; }

    internal VpnPage Vpn { get; }

    internal NotificationsPage Notifications { get; }

    internal Button OkButton { get; }

    internal Button CancelButton { get; }

    internal Button ApplyButton { get; }

    /// <summary>What the dialog tells screen readers: what the hotkey field recorded, Refresh.</summary>
    internal Announcer Announcer { get; }

    /// <summary>
    /// Puts the settings in force, on OK and Apply; the main window sets it to <see cref="SettingsApplier"/>'s.
    /// While it's null, OK and Apply only close or keep the dialog.
    /// </summary>
    internal Func<AppSettings, Task<SettingsApplyResult>>? Apply { get; set; }

    /// <summary>Shows a message box and returns the id of the button that closed it; tests replace it.</summary>
    internal Func<Dialog, int> ShowModalDialog { get; set; } = static dialog => dialog.ShowModal();

    /// <summary>Whether OK or Apply put a new interface language in force, which closed the dialog.</summary>
    public bool LanguageChanged { get; private set; }

    /// <summary>
    /// The settings as the pages show them, when every page can be saved. When one can't, its tab is chosen, a
    /// message says what's wrong, the field gets the focus, and the result is null.
    /// </summary>
    internal AppSettings? Collect() {
        (SettingsPage Page, FieldError? Error)[] checks = [
            (SettingsPage.General, General.Check()),
            (SettingsPage.Connection, Connection.Check()),
            (SettingsPage.Vpn, Vpn.Check()),
        ];

        foreach (var (page, error) in checks) {
            if (error is null) {
                continue;
            }

            Pages.SelectedIndex = (int)page;
            ShowMessage(error.Message, MessageDialogStyle.IconWarning);
            error.Field.SetFocus();
            return null;
        }

        return _original with {
            General = General.WriteTo(_original.General),
            Connection = Connection.WriteTo(_original.Connection),
            Vpn = Vpn.WriteTo(_original.Vpn),
            Notifications = Notifications.WriteTo(_original.Notifications),
        };
    }

    /// <summary>OK: puts the settings in force and closes the dialog; with a field out of range, stays open.</summary>
    internal async Task AcceptAsync() {
        if (await PutInForceAsync().ConfigureAwait(true) is not null && !IsBeingDeleted && IsModal) {
            EndModal(StandardId.Ok);
        }
    }

    /// <summary>
    /// Apply: puts the settings in force and stays open, saying so, unless the language changed, which closes it so
    /// the main window can be rebuilt in the new one.
    /// </summary>
    internal async Task ApplyAsync() {
        var result = await PutInForceAsync().ConfigureAwait(true);
        if (result is { LanguageChanged: true } && !IsBeingDeleted && IsModal) {
            EndModal(StandardId.Ok);
        } else if (result is { LanguageChanged: false, Problems.Count: 0 } && !IsDisposed) {
            // Nothing on the screen changes, so without this a screen reader user can't tell Apply did anything.
            Announcer.Announce(_("Settings applied"), AnnouncementPriority.Medium);
        }
    }

    /// <summary>
    /// Checks every page, then hands the settings to <see cref="Apply"/> and shows what couldn't be applied.
    /// </summary>
    /// <returns>What came of it; null when a page can't be saved, or OK or Apply is already at work.</returns>
    private async Task<SettingsApplyResult?> PutInForceAsync() {
        if (_applying) {
            return null;
        }

        var settings = Collect();
        if (settings is null) {
            return null;
        }

        if (Apply is null) {
            return new SettingsApplyResult(Saved: false, LanguageChanged: false, Problems: []);
        }

        _applying = true;
        SettingsApplyResult result;
        try {
            result = await Apply(settings).ConfigureAwait(true);
        } finally {
            _applying = false;
        }

        LanguageChanged |= result.LanguageChanged;
        if (result.Problems.Count > 0 && !IsDisposed) {
            ShowMessage(String.Join("\n", result.Problems), MessageDialogStyle.IconError);
        }

        return result;
    }

    private void ShowMessage(string message, MessageDialogStyle icon) {
        using var box = new MessageDialog(this, message, _("Settings"),
            MessageDialogStyle.Ok | icon | MessageDialogStyle.Center);
        ShowModalDialog(box);
    }

    /// <summary>The field the focus starts in on each page.</summary>
    private Window FirstField(SettingsPage page) => page switch {
        SettingsPage.Connection => Connection.Port,
        SettingsPage.Vpn => Vpn.UseProtection,
        SettingsPage.Notifications => Notifications.Finished,
        _ => General.Language,
    };
}
