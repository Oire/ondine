using Oire.Ondine.Services.Configuration;
using Oire.Ondine.Ui;

namespace Oire.Ondine.Tests.Ui;

/// <summary>
/// What a <see cref="MainWindow"/> needs, as fakes: the torrents, the kill switch, the metered state, and settings
/// in a temporary file. Build windows with it on the GUI thread.
/// </summary>
internal sealed class MainWindowFixture: IDisposable {
    private readonly TemporarySettings _settings;

    public MainWindowFixture(AppSettings? settings = null) => _settings = new TemporarySettings(settings);

    public FakeTorrentService Service { get; } = new();

    public FakeKillSwitchState KillSwitch { get; } = new();

    public FakeMeteredState Metered { get; } = new();

    public TemporarySettings Settings => _settings;

    /// <summary>A new main window over the fakes, not shown, adding torrents through <paramref name="adds"/>.</summary>
    public MainWindow Create(AddFlow? adds = null) => new(Service, KillSwitch, Metered, _settings.Service, adds);

    /// <summary>A host that makes its windows over the fakes, all adding through <paramref name="adds"/>.</summary>
    public MainWindowHost CreateHost(AddFlow? adds = null) => new(() => Create(adds));

    /// <summary>How many handlers the window side has on the fakes' events, all together.</summary>
    public int HandlerCount => Service.HandlerCount + KillSwitch.HandlerCount + Metered.HandlerCount;

    public void Dispose() => _settings.Dispose();
}
