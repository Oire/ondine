using System.Net;
using AwesomeAssertions;
using MonoTorrent.Client;
using Oire.Ondine.Engine;
using Oire.Ondine.Engine.Binding;
using Oire.Ondine.KillSwitch;
using Oire.Ondine.Tests.Engine;
using static Oire.Ondine.Tests.KillSwitch.FakeNetworkSource;

namespace Oire.Ondine.Tests.KillSwitch;

/// <summary>
/// <see cref="KillSwitchService"/> over <see cref="FakeNetworkSource"/>, with a recording engine, and at the end
/// with a real <see cref="TorrentService"/> bound to 127.0.0.1. The timer is off unless a test turns it on, so
/// each check happens when the test asks for it.
/// </summary>
public sealed class KillSwitchServiceTests: IAsyncLifetime {
    private const string VpnName = "wg0";

    private static readonly KillSwitchOptions On = new() { Enabled = true, AdapterName = VpnName };
    private static readonly AdapterInfo Ethernet = Adapter("Ethernet", "192.168.1.10", "2001:db8:1::10");
    private static readonly AdapterInfo Vpn = Adapter(VpnName, "10.64.0.2", "fd00::2");

    private readonly FakeNetworkSource _network = new();
    private readonly List<KillSwitchService> _created = [];
    private readonly EngineTestHost _host = new();

    public ValueTask InitializeAsync() => ValueTask.CompletedTask;

    public async ValueTask DisposeAsync() {
        foreach (var killSwitch in _created) {
            await killSwitch.DisposeAsync();
        }

        await _host.DisposeAsync();
    }

    [Fact]
    public async Task Off_StartsTheEngineAtOnceOnAnyAddress() {
        var engine = new RecordingEngineControl(killSwitchEnabled: false);
        var killSwitch = Create(engine, KillSwitchOptions.Off);

        await killSwitch.StartWatchingAsync();

        engine.Calls.Should().Equal("Start");
        engine.BindAddress.Mode.Should().Be(BindMode.Any);
        killSwitch.State.Should().Be(KillSwitchState.Off);
        killSwitch.Reason.Should().BeNull();
    }

    [Fact]
    public void On_StartsBlocked_UntilTheFirstCheck() {
        var killSwitch = Create(new RecordingEngineControl(killSwitchEnabled: true), On);

        killSwitch.State.Should().Be(KillSwitchState.Blocked);
        killSwitch.Reason.Should().Be("wg0 is not connected");
    }

    [Fact]
    public async Task On_WithoutAnAdapterChosen_SaysSo() {
        var killSwitch = Create(new RecordingEngineControl(killSwitchEnabled: true), new KillSwitchOptions { Enabled = true });

        await killSwitch.StartWatchingAsync();

        killSwitch.State.Should().Be(KillSwitchState.Blocked);
        killSwitch.Reason.Should().Be("No VPN adapter is chosen");
    }

    [Fact]
    public async Task On_NeverStartsTheEngineWithoutAUsableAdapter() {
        var engine = new RecordingEngineControl(killSwitchEnabled: true);
        var killSwitch = Create(engine, On);
        _network.Set(Ethernet);

        await killSwitch.StartWatchingAsync();
        _network.Set(Ethernet, Vpn with { IsUp = false });
        await killSwitch.EvaluateAsync();
        _network.Set(Ethernet, Vpn with { IPv4 = null });
        await killSwitch.EvaluateAsync();

        engine.Calls.Should().BeEmpty("nothing runs and nothing is bound, so there's nothing to stop either");
        engine.BindAddress.Mode.Should().Be(BindMode.Blocked);
        killSwitch.State.Should().Be(KillSwitchState.Blocked);
        killSwitch.Reason.Should().Be("wg0 is not connected");

        _network.Set(Ethernet, Vpn);
        await killSwitch.EvaluateAsync();

        engine.Calls.Should().Equal(["Rebind 10.64.0.2 fd00::2", "Start"], "the first start, even with automatic resume off");
        engine.ModesAtCall.Should().Equal(BindMode.Blocked, BindMode.Bound);
        engine.BindAddress.For(System.Net.Sockets.AddressFamily.InterNetwork).Should().Be(Vpn.IPv4);
        killSwitch.State.Should().Be(KillSwitchState.Protected);
        killSwitch.Reason.Should().BeNull();
    }

    [Fact]
    public async Task On_TheAdapterIsFoundByItsIdWhenItsNameChanged() {
        var engine = new RecordingEngineControl(killSwitchEnabled: true);
        var killSwitch = Create(engine, On with { AdapterName = "Old name", AdapterId = Vpn.Id });
        _network.Set(Ethernet, Vpn);

        await killSwitch.StartWatchingAsync();

        killSwitch.State.Should().Be(KillSwitchState.Protected);
        engine.Calls.Should().Equal("Rebind 10.64.0.2 fd00::2", "Start");
    }

    [Fact]
    public async Task On_AnotherAdapterThatTookTheVpnsName_IsNotUsed() {
        var engine = new RecordingEngineControl(killSwitchEnabled: true);
        var killSwitch = Create(engine, On with { AdapterId = "{the uninstalled VPN}" });
        var dongle = Adapter(VpnName, "192.168.1.20", id: "{a new USB adapter}") with {
            Kind = System.Net.NetworkInformation.NetworkInterfaceType.Ethernet,
        };
        _network.Set(Ethernet, dongle);

        await killSwitch.StartWatchingAsync();

        killSwitch.State.Should().Be(KillSwitchState.Blocked);
        killSwitch.Reason.Should().Be("wg0 is not connected");
        engine.Calls.Should().BeEmpty();
        engine.BindAddress.Mode.Should().Be(BindMode.Blocked);
    }

    [Theory]
    [InlineData(null, null, "", "the adapter is gone")]
    [InlineData("10.64.0.3", "fd00::2", "Rebind 10.64.0.3 fd00::2", "the IPv4 address changed")]
    [InlineData("10.64.0.2", "fd00::3", "Rebind 10.64.0.2 fd00::3", "the IPv6 address changed")]
    [InlineData("10.64.0.2", null, "Rebind 10.64.0.2 none", "the IPv6 address is gone")]
    public async Task AnAddressThatGoesOrChanges_StopsBeforeAnythingElse(
        string? ipv4,
        string? ipv6,
        string rebind,
        string because
    ) {
        var (engine, killSwitch) = await ProtectedAsync();
        var states = new List<(KillSwitchState State, string? Reason)>();
        killSwitch.StateChanged += (_, _) => states.Add((killSwitch.State, killSwitch.Reason));

        _network.Set(ipv4 is null ? [Ethernet] : [Ethernet, Adapter(VpnName, ipv4, ipv6)]);
        await killSwitch.EvaluateAsync();

        engine.Calls[0].Should().Be("StopForBlock", because);
        engine.ModesAtCall[0].Should().Be(BindMode.Bound, "the stop is the first thing that happens");

        if (ipv4 is null) {
            engine.Calls.Should().ContainSingle();
            engine.BindAddress.Mode.Should().Be(BindMode.Blocked);
            killSwitch.State.Should().Be(KillSwitchState.Blocked);
            killSwitch.Reason.Should().Be("wg0 is not connected");
            states.Should().Equal((KillSwitchState.Blocked, "wg0 is not connected"));
        } else {
            engine.Calls.Should().Equal(["StopForBlock", rebind], "a changed address is a block, and automatic resume is off");
            engine.ModesAtCall[1].Should().Be(BindMode.Blocked, "the new address is bound only after the stop");
            killSwitch.State.Should().Be(KillSwitchState.Protected);
            states.Should().Equal(
                [(KillSwitchState.Blocked, "wg0's address changed"), (KillSwitchState.Protected, null)],
                "the user hears of the block: VPN lost, then VPN back"
            );
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ALaterBlock_ResumesByItselfOnlyWithAutomaticResume(bool autoResume) {
        var (engine, killSwitch) = await ProtectedAsync(On with { AutoResume = autoResume });

        _network.Set(Ethernet);
        await killSwitch.EvaluateAsync();
        killSwitch.State.Should().Be(KillSwitchState.Blocked);
        _network.Set(Ethernet, Vpn);
        await killSwitch.EvaluateAsync();

        string[] expected = autoResume
            ? ["StopForBlock", "Rebind 10.64.0.2 fd00::2", "ResumeAfterBlock"]
            : ["StopForBlock", "Rebind 10.64.0.2 fd00::2"];
        engine.Calls.Should().Equal(expected);
        killSwitch.State.Should().Be(KillSwitchState.Protected);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AChangedAddressWhileProtected_ResumesByItselfOnlyWithAutomaticResume(bool autoResume) {
        var (engine, killSwitch) = await ProtectedAsync(On with { AutoResume = autoResume });

        _network.Set(Ethernet, Vpn with { IPv4 = IPAddress.Parse("10.64.0.9") });
        await killSwitch.EvaluateAsync();

        engine.Calls.Contains("ResumeAfterBlock").Should().Be(autoResume);
    }

    [Fact]
    public async Task UnchangedAddresses_DoNothing() {
        var (engine, killSwitch) = await ProtectedAsync();
        var changes = 0;
        killSwitch.StateChanged += (_, _) => Interlocked.Increment(ref changes);

        await killSwitch.EvaluateAsync();
        _network.Set(Vpn, Ethernet);
        await killSwitch.EvaluateAsync();

        engine.Calls.Should().BeEmpty();
        changes.Should().Be(0);
    }

    [Fact]
    public async Task TurningTheSwitchOnWhileRunning_StopsBindsAndResumes() {
        var engine = new RecordingEngineControl(killSwitchEnabled: false);
        var killSwitch = Create(engine, KillSwitchOptions.Off);
        _network.Set(Ethernet, Vpn);
        await killSwitch.StartWatchingAsync();
        engine.Clear();

        await killSwitch.ConfigureAsync(On);

        engine.Calls.Should().Equal(
            ["StopForBlock", "Rebind 10.64.0.2 fd00::2", "ResumeAfterBlock"],
            "the user asked for it, so it resumes although automatic resume is off"
        );
        engine.ModesAtCall.Should().Equal(BindMode.Any, BindMode.Blocked, BindMode.Bound);
        killSwitch.State.Should().Be(KillSwitchState.Protected);
    }

    [Fact]
    public async Task TurningTheSwitchOnWithoutTheAdapter_ResumesWhenProtectionIsFirstReached() {
        var engine = new RecordingEngineControl(killSwitchEnabled: false);
        var killSwitch = Create(engine, KillSwitchOptions.Off);
        _network.Set(Ethernet);
        await killSwitch.StartWatchingAsync();
        engine.Clear();

        await killSwitch.ConfigureAsync(On);

        engine.Calls.Should().Equal("StopForBlock");
        killSwitch.State.Should().Be(KillSwitchState.Blocked);

        _network.Set(Ethernet, Vpn);
        await killSwitch.EvaluateAsync();

        engine.Calls.Should().Equal("StopForBlock", "Rebind 10.64.0.2 fd00::2", "ResumeAfterBlock");
        killSwitch.State.Should().Be(KillSwitchState.Protected);

        // From now on a block is the VPN's doing, so it waits for the user.
        engine.Clear();
        _network.Set(Ethernet);
        await killSwitch.EvaluateAsync();
        _network.Set(Ethernet, Vpn);
        await killSwitch.EvaluateAsync();

        engine.Calls.Should().Equal("StopForBlock", "Rebind 10.64.0.2 fd00::2");
    }

    [Fact]
    public async Task ChoosingAnotherAdapter_ResumesOnItWhateverAutomaticResumeSays() {
        var (engine, killSwitch) = await ProtectedAsync();
        _network.Set(Ethernet, Vpn, Adapter("wg1", "10.65.0.2"));
        var states = new List<KillSwitchState>();
        killSwitch.StateChanged += (_, _) => states.Add(killSwitch.State);

        await killSwitch.ConfigureAsync(On with { AdapterName = "wg1" });

        engine.Calls.Should().Equal("StopForBlock", "Rebind 10.65.0.2 none", "ResumeAfterBlock");
        killSwitch.State.Should().Be(KillSwitchState.Protected);
        states.Should().BeEmpty("the user's own choice of adapter is no VPN loss, so it never shows as a block");
    }

    [Fact]
    public async Task TurningTheSwitchOffWhileBlocked_ResumesTheBlockSet() {
        var (engine, killSwitch) = await ProtectedAsync();
        _network.Set(Ethernet);
        await killSwitch.EvaluateAsync();
        engine.Clear();

        await killSwitch.ConfigureAsync(KillSwitchOptions.Off);

        engine.Calls.Should().Equal("Rebind any", "ResumeAfterBlock");
        engine.BindAddress.Mode.Should().Be(BindMode.Any);
        killSwitch.State.Should().Be(KillSwitchState.Off);
        killSwitch.Reason.Should().BeNull();
    }

    [Fact]
    public async Task TurningTheSwitchOffBeforeTheAdapterWasEverFound_StartsTheEngine() {
        var engine = new RecordingEngineControl(killSwitchEnabled: true);
        var killSwitch = Create(engine, On);
        await killSwitch.StartWatchingAsync();

        await killSwitch.ConfigureAsync(KillSwitchOptions.Off);

        engine.Calls.Should().Equal("Rebind any", "Start");
        killSwitch.State.Should().Be(KillSwitchState.Off);
    }

    [Fact]
    public async Task OverlappingChecks_CauseASingleStop() {
        var (engine, killSwitch) = await ProtectedAsync();
        engine.StopDelay = TimeSpan.FromMilliseconds(200);
        _network.Set(Ethernet);

        var checks = Enumerable.Range(0, 5).Select(_ => killSwitch.EvaluateAsync()).ToArray();
        _network.RaiseChanged();
        _network.RaiseChanged();
        await Task.WhenAll(checks);

        // Queued behind the checks the events started.
        await killSwitch.EvaluateAsync();

        engine.Calls.Should().Equal("StopForBlock");
        killSwitch.State.Should().Be(KillSwitchState.Blocked);
    }

    [Fact]
    public async Task ABindingFailure_LeavesTheStateBlockedWithTheReason() {
        var engine = new RecordingEngineControl(killSwitchEnabled: true) {
            RebindFailure = new BindingUnavailableException("The address went away."),
        };
        var killSwitch = Create(engine, On);
        _network.Set(Ethernet, Vpn);

        await killSwitch.StartWatchingAsync();

        engine.Calls.Should().Equal("Rebind 10.64.0.2 fd00::2");
        killSwitch.State.Should().Be(KillSwitchState.Blocked);
        killSwitch.Reason.Should().Be("Can't use wg0", "the exception's own text stays in the log");

        engine.RebindFailure = null;
        await killSwitch.EvaluateAsync();

        engine.Calls.Should().Equal("Rebind 10.64.0.2 fd00::2", "Rebind 10.64.0.2 fd00::2", "Start");
        killSwitch.State.Should().Be(KillSwitchState.Protected);
    }

    [Fact]
    public async Task AnAddressTheBindAddressRefuses_LeavesItBlocked() {
        var engine = new RecordingEngineControl(killSwitchEnabled: true);
        var killSwitch = Create(engine, On);
        _network.Set(Vpn with { IPv6 = IPAddress.Parse("fe80::2") });

        await killSwitch.StartWatchingAsync();

        engine.Calls.Should().NotContain("Start");
        killSwitch.State.Should().Be(KillSwitchState.Blocked);
        killSwitch.Reason.Should().Be("Can't use wg0");

        _network.Set(Vpn);
        await killSwitch.EvaluateAsync();

        killSwitch.State.Should().Be(KillSwitchState.Protected, "the next check recovers");
        engine.Calls[^1].Should().Be("Start");
    }

    [Fact]
    public async Task AFailedRead_BlocksWithAPlainReason_AndTheNextCheckRecovers() {
        var (engine, killSwitch) = await ProtectedAsync();
        _network.Failure = new InvalidOperationException("Object reference not set to an instance of an object.");

        await killSwitch.EvaluateAsync();

        engine.Calls.Should().Equal("StopForBlock");
        engine.BindAddress.Mode.Should().Be(BindMode.Blocked);
        killSwitch.State.Should().Be(KillSwitchState.Blocked);
        killSwitch.Reason.Should().Be("VPN protection couldn't check the adapter");

        _network.Failure = null;
        await killSwitch.EvaluateAsync();

        engine.Calls.Should().Equal("StopForBlock", "Rebind 10.64.0.2 fd00::2");
        killSwitch.State.Should().Be(KillSwitchState.Protected);
    }

    [Fact]
    public async Task AFailedStop_IsTriedAgainOnTheNextCheck() {
        var (engine, killSwitch) = await ProtectedAsync();
        engine.StopFailure = new IOException("The fast-resume file is in use.");
        _network.Set(Ethernet);

        await killSwitch.EvaluateAsync();

        killSwitch.State.Should().Be(KillSwitchState.Blocked);
        killSwitch.Reason.Should().Be("wg0 is not connected");
        engine.BindAddress.Mode.Should().Be(BindMode.Blocked);

        engine.StopFailure = null;
        engine.Clear();
        await killSwitch.EvaluateAsync();

        engine.Calls.Should().Equal(["StopForBlock"], "the stop didn't finish, so it's made again");
        await killSwitch.EvaluateAsync();
        engine.Calls.Should().Equal(["StopForBlock"], "once stopped, a block has nothing more to stop");
    }

    [Fact]
    public async Task AFailedStart_AfterTheRebind_StillBlocksTheEngine() {
        var engine = new RecordingEngineControl(killSwitchEnabled: true) {
            StartFailure = new InvalidOperationException("The engine is in a bad state."),
        };
        var killSwitch = Create(engine, On);
        _network.Set(Ethernet, Vpn);

        await killSwitch.StartWatchingAsync();

        engine.Calls.Should().Equal("Rebind 10.64.0.2 fd00::2", "Start", "StopForBlock");
        engine.BindAddress.Mode.Should().Be(BindMode.Blocked, "nothing stays bound once the start failed");
        killSwitch.State.Should().Be(KillSwitchState.Blocked);
        killSwitch.Reason.Should().Be("VPN protection couldn't check the adapter");

        engine.StartFailure = null;
        engine.Clear();
        await killSwitch.EvaluateAsync();

        engine.Calls.Should().Equal("Rebind 10.64.0.2 fd00::2", "Start");
        killSwitch.State.Should().Be(KillSwitchState.Protected);
    }

    [Fact]
    public async Task AFailedResume_AfterTheRebind_StillBlocksTheEngine_AndALaterLossStopsNothingTwice() {
        var (engine, killSwitch) = await ProtectedAsync(On with { AutoResume = true });
        _network.Set(Ethernet);
        await killSwitch.EvaluateAsync();
        engine.ResumeFailure = new InvalidOperationException("The engine is in a bad state.");
        engine.Clear();

        _network.Set(Ethernet, Vpn);
        await killSwitch.EvaluateAsync();

        engine.Calls.Should().Equal("Rebind 10.64.0.2 fd00::2", "ResumeAfterBlock", "StopForBlock");
        engine.BindAddress.Mode.Should().Be(BindMode.Blocked);
        killSwitch.State.Should().Be(KillSwitchState.Blocked);

        engine.Clear();
        _network.Set(Ethernet);
        await killSwitch.EvaluateAsync();

        engine.Calls.Should().BeEmpty("the engine is stopped for the block already");
        killSwitch.Reason.Should().Be("wg0 is not connected");
    }

    [Fact]
    public async Task AFailedUnbind_WhenTurnedOff_StaysBlockedWithAPlainReason_AndTriesAgain() {
        var (engine, killSwitch) = await ProtectedAsync();
        engine.RebindFailure = new InvalidOperationException("Object reference not set to an instance of an object.");

        await killSwitch.ConfigureAsync(KillSwitchOptions.Off);

        engine.Calls.Should().Equal("Rebind any");
        engine.Calls.Should().NotContain("Start");
        killSwitch.State.Should().Be(KillSwitchState.Blocked);
        killSwitch.Reason.Should().Be("VPN protection couldn't be turned off");

        engine.RebindFailure = null;
        await killSwitch.EvaluateAsync();

        engine.Calls.Should().Equal("Rebind any", "Rebind any", "ResumeAfterBlock");
        engine.BindAddress.Mode.Should().Be(BindMode.Any);
        killSwitch.State.Should().Be(KillSwitchState.Off);
    }

    [Fact]
    public async Task AChangeEvent_StartsACheck() {
        var (engine, killSwitch) = await ProtectedAsync();

        _network.Set(Ethernet);
        _network.RaiseChanged();

        await WaitUntilAsync(() => killSwitch.State == KillSwitchState.Blocked);
        engine.Calls.Should().Equal("StopForBlock");
    }

    [Fact]
    public async Task TheTimer_ChecksWithoutAnEvent() {
        var engine = new RecordingEngineControl(killSwitchEnabled: true);
        var killSwitch = Create(engine, On, TimeSpan.FromMilliseconds(50));
        _network.Set(Ethernet, Vpn);
        await killSwitch.StartWatchingAsync();

        _network.Set(Ethernet);

        await WaitUntilAsync(() => killSwitch.State == KillSwitchState.Blocked);
        engine.Calls.Should().Contain("StopForBlock");
    }

    [Fact]
    public async Task StateChanged_IsRaisedOnEachChange() {
        var engine = new RecordingEngineControl(killSwitchEnabled: true);
        var killSwitch = Create(engine, On);
        var states = new List<KillSwitchState>();
        killSwitch.StateChanged += (_, _) => states.Add(killSwitch.State);
        _network.Set(Ethernet, Vpn);

        await killSwitch.StartWatchingAsync();
        await killSwitch.EvaluateAsync();
        _network.Set(Ethernet);
        await killSwitch.EvaluateAsync();
        await killSwitch.ConfigureAsync(KillSwitchOptions.Off);

        states.Should().Equal(KillSwitchState.Protected, KillSwitchState.Blocked, KillSwitchState.Off);
    }

    [Fact]
    public async Task WithARealEngine_TheAdapterMissingAtStartup_MeansNoListenerNoDhtAndAddedTorrentsWait() {
        _host.BindAddress.SetBlocked();
        var service = _host.CreateService(
            EngineTestHost.TestOptions with { EnableDht = true, Port = EngineTestHost.FreePort() },
            start: false
        );
        var killSwitch = Create(service, On with { AdapterName = "Loopback VPN" });

        await killSwitch.StartWatchingAsync();

        killSwitch.State.Should().Be(KillSwitchState.Blocked);
        service.IsStarted.Should().BeFalse();
        service.EngineSettings.ListenEndPoints.Should().BeEmpty();
        service.EngineSettings.DhtEndPoint.Should().BeNull();

        var torrent = await TestTorrents.CreateAsync(_host.Sources, "Waiting", ("w.bin", 20_000));
        (await service.AddMagnetAsync(torrent.MagnetLink, _host.Downloads)).Outcome.Should().Be(AddOutcome.Added);
        await Task.Delay(300, TestContext.Current.CancellationToken);

        service.GetInfo(torrent.Id)!.Status.Should().Be(TorrentStatus.BlockedByVpn);
        service.EntryOf(torrent.Id)!.Manager.State.Should().Be(TorrentState.Stopped);
        (await service.ResumeAsync(torrent.Id)).Should().Be(ResumeResult.BlockedByVpn);
        service.GetInfo(torrent.Id)!.Status.Should().Be(TorrentStatus.BlockedByVpn);

        // DHT off before anything is bound, so nothing reaches past this machine once the "VPN" is up.
        await service.ApplyOptionsAsync(EngineTestHost.TestOptions);
        _network.Set(Adapter("Loopback VPN", "127.0.0.1"));
        await killSwitch.EvaluateAsync();

        killSwitch.State.Should().Be(KillSwitchState.Protected);
        service.IsStarted.Should().BeTrue();
        service.EngineSettings.ListenEndPoints["ipv4"].Address.Should().Be(IPAddress.Loopback);
        await EngineTestHost.WaitForAsync(service, torrent.Id, info => info.Status == TorrentStatus.FetchingDetails);
    }

    [Fact]
    public async Task WithARealEngine_LosingTheAdapter_BlocksTheTorrentsUntilTheUserResumesThem() {
        _host.BindAddress.SetBlocked();
        var service = _host.CreateService(start: false);
        var killSwitch = Create(service, On with { AdapterName = "Loopback VPN" });
        var vpn = Adapter("Loopback VPN", "127.0.0.1");
        _network.Set(vpn);
        await killSwitch.StartWatchingAsync();
        var torrent = await TestTorrents.CreateAsync(_host.Sources, "Shared", ("s.bin", 20_000));
        await service.AddTorrentFileAsync(torrent.TorrentPath, torrent.SeedFolder);
        await EngineTestHost.WaitForAsync(service, torrent.Id, info => info.Status == TorrentStatus.Seeding);

        _network.Set();
        await killSwitch.EvaluateAsync();

        killSwitch.State.Should().Be(KillSwitchState.Blocked);
        service.GetInfo(torrent.Id)!.Status.Should().Be(TorrentStatus.BlockedByVpn);
        service.EngineSettings.ListenEndPoints.Should().BeEmpty();

        _network.Set(vpn);
        await killSwitch.EvaluateAsync();
        await Task.Delay(300, TestContext.Current.CancellationToken);

        killSwitch.State.Should().Be(KillSwitchState.Protected);
        service.GetInfo(torrent.Id)!.Status.Should().Be(TorrentStatus.BlockedByVpn, "automatic resume is off");

        (await service.ResumeAsync(torrent.Id)).Should().Be(ResumeResult.Resumed);
        await EngineTestHost.WaitForAsync(service, torrent.Id, info => info.Status == TorrentStatus.Seeding);
    }

    [Fact]
    public async Task StopForBlock_TakesTheListenerAndDhtAwayBeforeStoppingTorrents() {
        var service = _host.CreateService(EngineTestHost.TestOptions with { Port = EngineTestHost.FreePort() });
        var torrent = await TestTorrents.CreateAsync(_host.Sources, "Listening", ("l.bin", 20_000));
        await service.AddTorrentFileAsync(torrent.TorrentPath, torrent.SeedFolder);
        await EngineTestHost.WaitForAsync(service, torrent.Id, info => info.Status == TorrentStatus.Seeding);
        service.EngineSettings.ListenEndPoints.Should().NotBeEmpty();
        var seenAtStop = new List<(int Listeners, IPEndPoint? Dht, BindMode Mode, TorrentState State)>();
        service.StoppingForBlock = entry => seenAtStop.Add((
            service.EngineSettings.ListenEndPoints.Count,
            service.EngineSettings.DhtEndPoint,
            _host.BindAddress.Mode,
            entry.Manager.State
        ));

        await service.StopForBlockAsync();

        seenAtStop.Should().Equal((0, null, BindMode.Blocked, TorrentState.Seeding));
        service.EntryOf(torrent.Id)!.Manager.State.Should().Be(TorrentState.Stopped);
    }

    [Fact]
    public async Task StopForBlock_TakesTheDhtEndPointAway() {
        // No torrent runs, so the engine never starts DHT and nothing is looked up.
        var service = _host.CreateService(EngineTestHost.TestOptions with { EnableDht = true, Port = EngineTestHost.FreePort() });
        service.EngineSettings.DhtEndPoint.Should().NotBeNull();
        service.EngineSettings.DhtEndPoint!.Address.Should().Be(IPAddress.Loopback);

        await service.StopForBlockAsync();

        service.EngineSettings.DhtEndPoint.Should().BeNull();
        service.EngineSettings.ListenEndPoints.Should().BeEmpty();
        _host.BindAddress.Mode.Should().Be(BindMode.Blocked);
    }

    private KillSwitchService Create(IEngineControl engine, KillSwitchOptions options, TimeSpan? interval = null) {
        var killSwitch = new KillSwitchService(_network, engine, options, interval: interval ?? Timeout.InfiniteTimeSpan);
        _created.Add(killSwitch);
        return killSwitch;
    }

    /// <summary>A kill switch on <see cref="Vpn"/> that reached Protected, with the calls so far forgotten.</summary>
    private async Task<(RecordingEngineControl Engine, KillSwitchService KillSwitch)> ProtectedAsync(
        KillSwitchOptions? options = null
    ) {
        var engine = new RecordingEngineControl(killSwitchEnabled: true);
        var killSwitch = Create(engine, options ?? On);
        _network.Set(Ethernet, Vpn);
        await killSwitch.StartWatchingAsync();
        killSwitch.State.Should().Be(KillSwitchState.Protected);
        engine.Clear();
        return (engine, killSwitch);
    }

    private static async Task WaitUntilAsync(Func<bool> condition) {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));

        while (!condition()) {
            await Task.Delay(20, timeout.Token);
        }
    }
}
