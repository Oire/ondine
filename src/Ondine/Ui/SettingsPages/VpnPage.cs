using Oire.Ondine.KillSwitch;
using Oire.Ondine.Services.Configuration;
using Serilog;
using WxKit;
using static WxKit.Gettext;

namespace Oire.Ondine.Ui.SettingsPages;

/// <summary>
/// The VPN protection page of Settings: the kill switch on or off, the adapter it keeps the torrents on, automatic
/// resume, and the kill switch's state. Refresh reads the adapters and the state again; nothing changes under the
/// user by itself.
/// </summary>
/// <remarks>
/// The adapter list shows likely VPNs first and leaves out system noise (<see cref="AdapterClassifier"/>), unless
/// Show all adapters is checked. That check box only changes what's listed, so it isn't saved.
/// </remarks>
internal sealed class VpnPage: Panel {
    private static readonly ILogger Logger = Log.ForContext<VpnPage>();

    private readonly IKillSwitchState _killSwitch;
    private readonly Func<IReadOnlyList<AdapterInfo>> _adapters;
    private readonly IAnnouncer _announcer;
    private readonly List<(string Name, string Id)> _choices = [];

    /// <param name="parent">The dialog's notebook.</param>
    /// <param name="settings">The VPN protection settings to show.</param>
    /// <param name="killSwitch">The kill switch, for its state.</param>
    /// <param name="adapters">Reads the network adapters there are now.</param>
    /// <param name="announcer">The dialog's announcer, for Refresh.</param>
    public VpnPage(Window parent, VpnSettings settings, IKillSwitchState killSwitch,
        Func<IReadOnlyList<AdapterInfo>> adapters, IAnnouncer announcer) : base(parent) {
        ArgumentNullException.ThrowIfNull(settings);
        _killSwitch = killSwitch ?? throw new ArgumentNullException(nameof(killSwitch));
        _adapters = adapters ?? throw new ArgumentNullException(nameof(adapters));
        _announcer = announcer ?? throw new ArgumentNullException(nameof(announcer));
        var column = new BoxSizer(Orientation.Vertical);

        UseProtection = PageLayout.CheckBox(this, _("&Use VPN protection (the kill switch)"), settings.Enabled);
        PageLayout.Add(column, UseProtection);
        PageLayout.Add(column, PageLayout.Note(this, _(
            "With VPN protection on, torrents connect only through the adapter chosen here, and stop the moment its "
            + "address goes or changes."), UseProtection));

        var form = PageLayout.Form(this);
        PageLayout.AddLabel(this, form, _("VPN &network adapter:"));
        Adapter = new Choice(this);
        RefreshButton = new Button(this, _("&Refresh"));
        RefreshButton.Click += (_, _) => Refresh();
        var adapterRow = new BoxSizer(Orientation.Horizontal);
        adapterRow.Add(Adapter, new SizerFlags(1).CenterVertical().Border(Direction.Right, PageLayout.Gap(this)));
        adapterRow.Add(RefreshButton, SizerFlags.Default.CenterVertical());
        form.Add(adapterRow, SizerFlags.Default.Expand());
        PageLayout.Add(column, this, form);

        ShowAll = PageLayout.CheckBox(this, _("Show a&ll adapters"), isChecked: false);
        ShowAll.CheckedChanged += (_, _) => {
            var chosen = ChosenAdapter;
            ShowAdapters(chosen?.Name, chosen?.Id);
        };
        PageLayout.Add(column, ShowAll);

        AutoResume = PageLayout.CheckBox(this, _("Automatically r&esume torrents when the VPN is back"),
            settings.AutoResume);
        PageLayout.Add(column, AutoResume);

        var stateForm = PageLayout.Form(this);
        PageLayout.AddLabel(this, stateForm, _("Current &state:"));
        State = new TextCtrl(this, style: TextCtrlStyle.ReadOnly);

        // wxWidgets leaves a read-only single-line field out of the Tab order on Windows.
        State.EnableFocusFromKeyboard();
        State.MinSize = new Size(GetTextExtent(new string('x', 40)).Width, -1);
        stateForm.Add(State, SizerFlags.Default.Expand().CenterVertical());
        PageLayout.Add(column, this, stateForm);

        PageLayout.Add(column, PageLayout.Note(this, _(
            "Proxy-based tools, such as Xray, sing-box, v2rayN, Hiddify or Outline, appear here only in their TUN mode, "
            + "which makes them a network adapter. Turn it on in the tool first."), Adapter));

        ShowAdapters(settings.AdapterName, settings.AdapterId);
        ShowState();
        PageLayout.Finish(this, column);
    }

    internal CheckBox UseProtection { get; }

    internal Choice Adapter { get; }

    internal Button RefreshButton { get; }

    /// <summary>Show all adapters: every adapter but the loopback one, not only the likely VPNs and connected ones.</summary>
    internal CheckBox ShowAll { get; }

    internal CheckBox AutoResume { get; }

    internal TextCtrl State { get; }

    /// <summary>The adapter chosen, or null when none is.</summary>
    public (string Name, string Id)? ChosenAdapter =>
        Adapter.SelectedIndex >= 0 && Adapter.SelectedIndex < _choices.Count ? _choices[Adapter.SelectedIndex] : null;

    /// <summary>The kill switch's state in words: "Off", "Protected by the VPN" or why it blocks.</summary>
    public static string StateText(KillSwitchState state, string? reason) => state switch {
        KillSwitchState.Protected => _("Protected by the VPN"),
        KillSwitchState.Blocked => String.IsNullOrWhiteSpace(reason)
            ? _("Blocked, the VPN is off")
            : _("Blocked: {0}", reason),
        _ => _("Off"),
    };

    /// <summary>
    /// How an adapter is listed: its name, and its description when that says more: "WireGuard (WireGuard
    /// Tunnel)".
    /// </summary>
    public static string AdapterText(AdapterInfo adapter) {
        ArgumentNullException.ThrowIfNull(adapter);
        return String.IsNullOrWhiteSpace(adapter.Description)
            || String.Equals(adapter.Description, adapter.Name, StringComparison.OrdinalIgnoreCase)
            ? adapter.Name
            // TRANSLATORS: A network adapter in Settings: its name, then the driver's description of it.
            : _("{0} ({1})", adapter.Name, adapter.Description);
    }

    /// <summary>What's wrong with the page, or null when it can be saved.</summary>
    public FieldError? Check() => UseProtection.IsChecked && ChosenAdapter is null
        ? new FieldError(Adapter, _("Choose the VPN's network adapter, or turn VPN protection off."))
        : null;

    /// <summary><paramref name="settings"/> with the page's values; the adapter stays as it was when none is chosen.</summary>
    public VpnSettings WriteTo(VpnSettings settings) {
        ArgumentNullException.ThrowIfNull(settings);
        var adapter = ChosenAdapter;
        return settings with {
            Enabled = UseProtection.IsChecked,
            AdapterName = adapter?.Name ?? settings.AdapterName,
            AdapterId = adapter?.Id ?? settings.AdapterId,
            AutoResume = AutoResume.IsChecked,
        };
    }

    /// <summary>Refresh: reads the adapters and the kill switch's state again, keeping the adapter chosen.</summary>
    internal void Refresh() {
        var chosen = ChosenAdapter;
        ShowAdapters(chosen?.Name, chosen?.Id);
        ShowState();
        _announcer.Announce(
            _n("Refreshed, {0} adapter", "Refreshed, {0} adapters", Adapter.Items.Count, Adapter.Items.Count),
            AnnouncementPriority.Medium
        );
    }

    /// <summary>
    /// Lists the adapters as <see cref="AdapterClassifier.Arrange"/> orders them (every one but the loopback adapter
    /// with Show all adapters checked), and chooses the one <see cref="AdapterMatcher"/> finds (by
    /// <paramref name="id"/>, or <paramref name="name"/>), which is listed whatever the rules say. One chosen before
    /// that isn't there now is listed first, as not connected, so it stays chosen.
    /// </summary>
    private void ShowAdapters(string? name, string? id) {
        IReadOnlyList<AdapterInfo> all;
        try {
            all = [.. _adapters().Where(static adapter => !adapter.IsLoopback)];
        } catch (Exception ex) when (ex is not OutOfMemoryException) {
            Logger.Error(ex, "Settings: the network adapters couldn't be read");
            all = [];
        }

        _choices.Clear();
        List<string> labels = [];
        var found = AdapterMatcher.Find(all, name, id);
        var adapters = AdapterClassifier.Arrange(all, ShowAll.IsChecked, found);
        if (found is null && !String.IsNullOrEmpty(name)) {
            _choices.Add((name, id ?? String.Empty));
            // TRANSLATORS: The adapter chosen in Settings, which isn't there now.
            labels.Add(_("{0} (not connected)", name));
        }

        foreach (var adapter in adapters) {
            _choices.Add((adapter.Name, adapter.Id));
            labels.Add(AdapterText(adapter));
        }

        Adapter.Set(labels);
        var selection = found is null
            ? (String.IsNullOrEmpty(name) ? -1 : 0)
            : _choices.FindIndex(choice => choice.Name == found.Name && choice.Id == found.Id);
        if (selection >= 0) {
            Adapter.SelectedIndex = selection;
        }
    }

    private void ShowState() => State.ChangeValue(StateText(_killSwitch.State, _killSwitch.Reason));
}
