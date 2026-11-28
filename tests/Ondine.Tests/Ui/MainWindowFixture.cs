using Oire.Ondine.KillSwitch;
using Oire.Ondine.Services.Configuration;
using Oire.Ondine.Ui;
using Oire.Ondine.Ui.SettingsPages;

namespace Oire.Ondine.Tests.Ui;

/// <summary>
/// What a <see cref="MainWindow"/> needs, as fakes: the torrents, the kill switch, the metered state, starting with
/// Windows, the network adapters, and settings in a temporary file. Build windows with it on the GUI thread.
/// </summary>
internal sealed class MainWindowFixture: IDisposable {
    private readonly TemporarySettings _settings;

    public MainWindowFixture(AppSettings? settings = null) => _settings = new TemporarySettings(settings);

    public FakeTorrentService Service { get; } = new();

    public FakeKillSwitchState KillSwitch { get; } = new();

    public FakeMeteredState Metered { get; } = new();

    public FakeAutostart Autostart { get; } = new();

    /// <summary>The update checks; it finds nothing until told to.</summary>
    public FakeUpdateService Updates { get; } = new();

    /// <summary>The network adapters the VPN protection page of Settings lists.</summary>
    public List<AdapterInfo> Adapters { get; } = [];

    public TemporarySettings Settings => _settings;

    /// <summary>
    /// A new main window over the fakes, not shown, adding torrents through <paramref name="adds"/>, with its
    /// Settings put in force by <paramref name="applier"/>.
    /// </summary>
    public MainWindow Create(TorrentAdder? adds = null, SettingsApplier? applier = null) =>
        new(Service, KillSwitch, Metered, _settings.Service, adds, applier, () => [.. Adapters], Updates);

    /// <summary>
    /// A host that makes its windows over the fakes, all adding through <paramref name="adds"/>, with an applier of
    /// its own (<see cref="Applier"/>) that rebuilds them for a language change.
    /// </summary>
    public MainWindowHost CreateHost(TorrentAdder? adds = null) {
        SettingsApplier? applier = null;
        var host = new MainWindowHost(() => Create(adds, applier));
        Applier = applier = CreateApplier(host);
        return host;
    }

    /// <summary>The applier of the last host <see cref="CreateHost"/> made.</summary>
    public SettingsApplier? Applier { get; private set; }

    /// <summary>A settings applier over the fakes, rebuilding <paramref name="host"/>'s window when there's one.</summary>
    public SettingsApplier CreateApplier(MainWindowHost? host = null) =>
        new(_settings.Service, Service, KillSwitch, Metered, Autostart, host);

    /// <summary>How many handlers the window side has on the fakes' events, all together.</summary>
    public int HandlerCount => Service.HandlerCount + KillSwitch.HandlerCount + Metered.HandlerCount;

    public void Dispose() => _settings.Dispose();
}
