using AwesomeAssertions;
using Oire.Ondine.Engine;
using Oire.Ondine.KillSwitch;
using Oire.Ondine.Services;
using Oire.Ondine.Services.Configuration;
using Oire.Ondine.Tests.KillSwitch;
using Oire.Ondine.Ui;
using WxKit;

namespace Oire.Ondine.Tests.Ui;

/// <summary>
/// <see cref="Notifier"/>, with fakes: each background event reaches the notification sink, plays its sound and is
/// announced, as far as the settings let it; the events come from thread-pool threads, as the engine's do.
/// </summary>
public sealed class NotifierTests {
    private readonly FakeTorrentService _torrents = new();
    private readonly FakeKillSwitchState _killSwitch = new();
    private readonly FakeMeteredState _metered = new();
    private readonly FakeNotificationSink _sink = new();
    private readonly FakeSoundPlayer _sounds = new();
    private readonly FakeAnnouncer _announcer = new();
    private NotificationSettings _settings = new();
    private bool _inFront = true;

    private Notifier Create() => new(
        _torrents,
        _killSwitch,
        _metered,
        () => _settings,
        _sink,
        _sounds,
        () => _inFront ? _announcer : null
    );

    /// <summary>Runs <paramref name="raise"/> on a thread-pool thread, then lets what it posted run.</summary>
    private static async Task RaiseInBackground(Action raise) {
        await Task.Run(raise);
        await Drain();
    }

    /// <summary>Waits until everything posted to the GUI thread so far has run.</summary>
    private static Task Drain() {
        TaskCompletionSource done = new(TaskCreationOptions.RunContinuationsAsynchronously);
        Application.Post(done.SetResult);
        return done.Task;
    }

    private static TorrentInfo Failed(string name, string? error) =>
        Torrents.Make("a", TorrentStatus.Error, name: name) with { ErrorText = error };

    [Fact]
    public Task AFinishedDownload_IsToldEveryWay() => Gui.Run(async () => {
        using var notifier = Create();

        await RaiseInBackground(() => _torrents.RaiseFinished(Torrents.Make("a", name: "Ubuntu 24.04")));

        _sounds.Played.Should().Equal(SoundEvent.Finished);
        _sink.Shown.Should().Equal(("Download finished", "Ubuntu 24.04 finished downloading.", MessageIcon.Information));
        _announcer.Announced.Should().Equal(("Ubuntu 24.04 finished downloading.", AnnouncementPriority.Medium));
    });

    [Fact]
    public Task AnError_IsShownWithTheErrorIcon() => Gui.Run(async () => {
        using var notifier = Create();

        await RaiseInBackground(() => _torrents.RaiseFailed(Failed("Debian", "Not enough disk space")));
        await RaiseInBackground(() => _torrents.RaiseFailed(Failed("", null)));

        _sounds.Played.Should().Equal(SoundEvent.Error, SoundEvent.Error);
        _sink.Shown.Should().Equal(
            ("Torrent error", "Debian stopped with an error: Not enough disk space.", MessageIcon.Error),
            ("Torrent error", "A torrent stopped with an error: Unknown error.", MessageIcon.Error)
        );
        _announcer.Announced.Select(static announced => announced.Priority)
            .Should().AllSatisfy(static priority => priority.Should().Be(AnnouncementPriority.Medium));
    });

    [Fact]
    public Task VpnLost_HasTheWarningIcon_AndIsAnnouncedAtHighPriority() => Gui.Run(async () => {
        _killSwitch.Change(KillSwitchState.Protected);
        using var notifier = Create();

        await RaiseInBackground(() => _killSwitch.Change(KillSwitchState.Blocked, "WireGuard is not connected"));

        _sounds.Played.Should().Equal(SoundEvent.VpnLost);
        _sink.Shown.Should().Equal((
            "VPN lost",
            "WireGuard is not connected. Torrents are stopped until the VPN is back.",
            MessageIcon.Warning
        ));
        _announcer.Announced.Should().Equal(("VPN lost. Torrents stopped.", AnnouncementPriority.High));
    });

    [Fact]
    public Task VpnBack_IsToldAfterALoss() => Gui.Run(async () => {
        _killSwitch.Change(KillSwitchState.Protected);
        using var notifier = Create();

        await RaiseInBackground(() => _killSwitch.Change(KillSwitchState.Blocked, "WireGuard is not connected"));
        await RaiseInBackground(() => _killSwitch.Change(KillSwitchState.Blocked, "WireGuard has no address"));
        await RaiseInBackground(() => _killSwitch.Change(KillSwitchState.Protected));

        _sounds.Played.Should().Equal(SoundEvent.VpnLost, SoundEvent.VpnBack);
        _sink.Shown.Select(static shown => shown.Title).Should().Equal("VPN lost", "VPN back");
        _sink.Shown[1].Message.Should().Be("Ondine is protected by the VPN again.");
        _announcer.Announced[1].Should().Be(("Ondine is protected by the VPN again.", AnnouncementPriority.Medium));
    });

    [Fact]
    public Task AChangedVpnAddress_FromTheRealKillSwitch_IsVpnLostThenVpnBack() => Gui.Run(async () => {
        var network = new FakeNetworkSource();
        network.Set(FakeNetworkSource.Adapter("wg0", "10.64.0.2"));
        var engine = new RecordingEngineControl(killSwitchEnabled: true);
        await using var killSwitch = new KillSwitchService(network, engine,
            new KillSwitchOptions { Enabled = true, AdapterName = "wg0" }, interval: Timeout.InfiniteTimeSpan);
        await Task.Run(killSwitch.StartWatchingAsync);
        killSwitch.State.Should().Be(KillSwitchState.Protected);
        using var notifier = new Notifier(_torrents, killSwitch, _metered, () => _settings, _sink, _sounds,
            () => _announcer);

        network.Set(FakeNetworkSource.Adapter("wg0", "10.64.0.9"));
        await Task.Run(killSwitch.EvaluateAsync);
        await Drain();

        engine.Calls.Should().Contain("StopForBlock");
        _sounds.Played.Should().Equal(SoundEvent.VpnLost, SoundEvent.VpnBack);
        _sink.Shown.Select(static shown => shown.Title).Should().Equal("VPN lost", "VPN back");
        _sink.Shown[0].Message.Should().Be("wg0's address changed. Torrents are stopped until the VPN is back.");
    });

    [Fact]
    public Task AnotherAdapterChosenInSettings_FromTheRealKillSwitch_IsNoVpnLoss() => Gui.Run(async () => {
        var network = new FakeNetworkSource();
        network.Set(FakeNetworkSource.Adapter("wg0", "10.64.0.2"), FakeNetworkSource.Adapter("wg1", "10.65.0.2"));
        var engine = new RecordingEngineControl(killSwitchEnabled: true);
        await using var killSwitch = new KillSwitchService(network, engine,
            new KillSwitchOptions { Enabled = true, AdapterName = "wg0", AdapterId = "{wg0}" },
            interval: Timeout.InfiniteTimeSpan);
        await Task.Run(killSwitch.StartWatchingAsync);
        killSwitch.State.Should().Be(KillSwitchState.Protected);
        using var notifier = new Notifier(_torrents, killSwitch, _metered, () => _settings, _sink, _sounds,
            () => _announcer);

        await Task.Run(() => killSwitch.ConfigureAsync(
            new KillSwitchOptions { Enabled = true, AdapterName = "wg1", AdapterId = "{wg1}" }));
        await Drain();

        engine.Calls.Should().Contain("Rebind 10.65.0.2 none");
        killSwitch.State.Should().Be(KillSwitchState.Protected);
        _sounds.Played.Should().BeEmpty();
        _sink.Shown.Should().BeEmpty();
        _announcer.Announced.Should().BeEmpty();
    });

    [Fact]
    public Task TheFirstProtection_AfterStartingBlocked_IsntVpnBack() => Gui.Run(async () => {
        // With the kill switch on, it starts blocked until its first check finds the adapter.
        _killSwitch.Change(KillSwitchState.Blocked, "WireGuard is not connected");
        using var notifier = Create();

        await RaiseInBackground(() => _killSwitch.Change(KillSwitchState.Protected));
        await RaiseInBackground(() => _killSwitch.Change(KillSwitchState.Off));

        _sounds.Played.Should().BeEmpty();
        _sink.Shown.Should().BeEmpty();
        _announcer.Announced.Should().BeEmpty();
    });

    [Fact]
    public Task QuickChanges_AreToldInOrder() => Gui.Run(async () => {
        _killSwitch.Change(KillSwitchState.Protected);
        using var notifier = Create();

        // Both raised before either posted handler runs.
        await Task.Run(() => {
            _killSwitch.Change(KillSwitchState.Blocked);
            _killSwitch.Change(KillSwitchState.Protected);
        });
        await Drain();

        _sounds.Played.Should().Equal(SoundEvent.VpnLost, SoundEvent.VpnBack);
        _sink.Shown[0].Message.Should().Be("Torrents are stopped until the VPN is back.");
    });

    [Fact]
    public Task AMeteredNetwork_IsToldWhenItPausedTorrents_AndTheResume() => Gui.Run(async () => {
        using var notifier = Create();
        _torrents.Snapshot = [Torrents.Make("a", TorrentStatus.PausedMetered), Torrents.Make("b", TorrentStatus.Seeding)];

        await RaiseInBackground(() => _metered.Change(isMetered: true));
        _torrents.Snapshot = [Torrents.Make("a"), Torrents.Make("b", TorrentStatus.Seeding)];
        await RaiseInBackground(() => _metered.Change(isMetered: false));

        _sounds.Played.Should().Equal(SoundEvent.Metered, SoundEvent.Metered);
        _sink.Shown.Should().Equal(
            ("Paused: metered network", "Torrents resume when the network isn't metered any more.", MessageIcon.Information),
            ("Resumed", "The network isn't metered any more, so torrents resumed.", MessageIcon.Information)
        );
        _announcer.Announced.Select(static announced => announced.Message)
            .Should().Equal("Paused: metered network.", "The network isn't metered any more, so torrents resumed.");
    });

    [Fact]
    public Task AMeteredNetwork_ThatPausedNothing_IsntTold() => Gui.Run(async () => {
        using var notifier = Create();
        _torrents.Snapshot = [Torrents.Make("a")];

        await RaiseInBackground(() => _metered.Change(isMetered: true));
        await RaiseInBackground(() => _metered.Change(isMetered: false));

        _sounds.Played.Should().BeEmpty();
        _sink.Shown.Should().BeEmpty();
    });

    [Fact]
    public Task WithSoundsOff_NothingPlays() => Gui.Run(async () => {
        _settings = new NotificationSettings { Sounds = false };
        using var notifier = Create();

        await RaiseInBackground(() => _torrents.RaiseFinished(Torrents.Make("a")));

        _sounds.Played.Should().BeEmpty();
        _sink.Shown.Should().ContainSingle();
    });

    [Fact]
    public Task WithNotificationsOff_TheSoundStillPlays() => Gui.Run(async () => {
        _settings = new NotificationSettings { Toasts = false };
        using var notifier = Create();

        await RaiseInBackground(() => _torrents.RaiseFinished(Torrents.Make("a")));

        _sounds.Played.Should().Equal(SoundEvent.Finished);
        _sink.Shown.Should().BeEmpty();
        _announcer.Announced.Should().ContainSingle();
    });

    [Fact]
    public Task AnEventTurnedOff_IsntToldAtAll() => Gui.Run(async () => {
        _settings = new NotificationSettings { Finished = false };
        using var notifier = Create();

        await RaiseInBackground(() => _torrents.RaiseFinished(Torrents.Make("a")));
        await RaiseInBackground(() => _torrents.RaiseFailed(Failed("b", "Disk full")));

        _sounds.Played.Should().Equal(SoundEvent.Error);
        _sink.Shown.Select(static shown => shown.Title).Should().Equal("Torrent error");
        _announcer.Announced.Should().ContainSingle();
    });

    [Fact]
    public Task TheSettings_AreReadForEachEvent() => Gui.Run(async () => {
        using var notifier = Create();

        await RaiseInBackground(() => _torrents.RaiseFinished(Torrents.Make("a")));
        _settings = new NotificationSettings { Sounds = false };
        await RaiseInBackground(() => _torrents.RaiseFinished(Torrents.Make("b")));

        _sounds.Played.Should().ContainSingle();
        _sink.Shown.Should().HaveCount(2);
    });

    [Fact]
    public Task WithTheWindowBehindOthers_NothingIsAnnounced_ButTheRestHappens() => Gui.Run(async () => {
        _inFront = false;
        using var notifier = Create();

        await RaiseInBackground(() => _torrents.RaiseFinished(Torrents.Make("a")));

        _announcer.Announced.Should().BeEmpty();
        _sounds.Played.Should().ContainSingle();
        _sink.Shown.Should().ContainSingle();
    });

    [Fact]
    public Task OnceDisposed_ItHasNoHandlers_AndTellsNothing() => Gui.Run(async () => {
        var notifier = Create();
        _torrents.HandlerCount.Should().Be(2);
        _killSwitch.HandlerCount.Should().Be(1);
        _metered.HandlerCount.Should().Be(1);

        // An event already posted when it goes is dropped too: raised here, its handler runs only later.
        _torrents.RaiseFinished(Torrents.Make("a"));
        notifier.Dispose();
        await Drain();
        await RaiseInBackground(() => _torrents.RaiseFinished(Torrents.Make("b")));

        _torrents.HandlerCount.Should().Be(0);
        _killSwitch.HandlerCount.Should().Be(0);
        _metered.HandlerCount.Should().Be(0);
        _sink.Shown.Should().BeEmpty();
        _sounds.Played.Should().BeEmpty();
    });
}
