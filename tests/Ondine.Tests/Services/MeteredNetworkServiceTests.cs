using System.Net;
using AwesomeAssertions;
using MonoTorrent.Client;
using Oire.Ondine.Engine;
using Oire.Ondine.Services;
using Oire.Ondine.Tests.Engine;
using NetworkCostType = Windows.Networking.Connectivity.NetworkCostType;

namespace Oire.Ondine.Tests.Services;

/// <summary>
/// <see cref="MeteredNetworkService"/>: when the connection counts as metered, when torrents are held and let
/// go, and, on a real <see cref="TorrentService"/> bound to 127.0.0.1, what the holds do to the torrents.
/// </summary>
/// <remarks>
/// The tests that drive the engine run on the runner's thread with their own timeouts, never inside
/// <c>Gui.Run</c>.
/// </remarks>
public sealed class MeteredNetworkServiceTests: IAsyncLifetime {
    private readonly EngineTestHost _host = new();
    private readonly FakeConnectionCostSource _source = new();

    public ValueTask InitializeAsync() => ValueTask.CompletedTask;

    public ValueTask DisposeAsync() => _host.DisposeAsync();

    [Fact]
    public void AFixedOrVariableCost_IsMetered_AndAnUnrestrictedOrUnknownOneIsNot() {
        MeteredNetworkService.IsMeteredNetwork([FakeConnectionCostSource.Wifi(NetworkCostType.Fixed)]).Should().BeTrue();
        MeteredNetworkService.IsMeteredNetwork([FakeConnectionCostSource.Wifi(NetworkCostType.Variable)]).Should().BeTrue();
        MeteredNetworkService.IsMeteredNetwork([FakeConnectionCostSource.Wifi(NetworkCostType.Unrestricted)]).Should().BeFalse();
        MeteredNetworkService.IsMeteredNetwork([FakeConnectionCostSource.Wifi(NetworkCostType.Unknown)]).Should().BeFalse();
        MeteredNetworkService.IsMeteredNetwork([]).Should().BeFalse();
    }

    [Fact]
    public void RoamingOrBeingOverTheDataLimit_IsMetered() {
        MeteredNetworkService.IsMeteredNetwork([FakeConnectionCostSource.FreeWifi() with { IsRoaming = true }])
            .Should().BeTrue();
        MeteredNetworkService.IsMeteredNetwork([FakeConnectionCostSource.FreeWifi() with { IsOverDataLimit = true }])
            .Should().BeTrue();
    }

    [Fact]
    public void AVpnProfile_IsIgnored() {
        MeteredNetworkService.IsMeteredNetwork([
            FakeConnectionCostSource.Vpn(NetworkCostType.Fixed),
            FakeConnectionCostSource.FreeWifi(),
        ]).Should().BeFalse("a metered VPN over an unmetered link isn't a metered connection");
        MeteredNetworkService.IsMeteredNetwork([
            FakeConnectionCostSource.Vpn(NetworkCostType.Unrestricted),
            FakeConnectionCostSource.MeteredWifi(),
        ]).Should().BeTrue("the link underneath the VPN is what costs");
    }

    [Fact]
    public void ANetworkWithoutInternetAccess_IsIgnored() =>
        MeteredNetworkService.IsMeteredNetwork([
            FakeConnectionCostSource.MeteredWifi() with { HasInternetAccess = false },
            FakeConnectionCostSource.FreeWifi(),
        ]).Should().BeFalse();

    [Fact]
    public async Task AHoldThatFails_IsTriedAgainOnTheNextCheck_AndToldOfThen() {
        var control = new RecordingMeteredControl();
        await using var service = new MeteredNetworkService(_source, control, pauseOnMetered: true);
        await service.StartAsync();
        var changes = 0;
        service.Changed += (_, _) => Interlocked.Increment(ref changes);
        control.Failure = new InvalidOperationException("The engine is in a bad state.");

        _source.Set(FakeConnectionCostSource.MeteredWifi());
        await service.EvaluateAsync();

        service.IsMetered.Should().BeFalse("the change isn't recorded while the torrents didn't follow it");
        changes.Should().Be(0);

        control.Failure = null;
        await service.EvaluateAsync();

        control.Calls.Should().Equal("Release", "Hold", "Hold");
        service.IsMetered.Should().BeTrue();
        changes.Should().Be(1);
    }

    [Fact]
    public async Task TheFirstCheck_OnAnUnmeteredNetwork_ReleasesTheHoldsOfTheLastSession() {
        var control = new RecordingMeteredControl();
        await using var service = new MeteredNetworkService(_source, control, pauseOnMetered: true);

        await service.StartAsync();

        service.IsMetered.Should().BeFalse();
        control.Calls.Should().Equal("Release");
    }

    [Fact]
    public async Task TheFirstCheck_OnAMeteredNetwork_Holds() {
        _source.Set(FakeConnectionCostSource.MeteredWifi());
        var control = new RecordingMeteredControl();
        await using var service = new MeteredNetworkService(_source, control, pauseOnMetered: true);

        await service.StartAsync();

        service.IsMetered.Should().BeTrue();
        control.Calls.Should().Equal("Hold");
    }

    [Fact]
    public async Task TurningMetered_Holds_AndTurningUnmetered_Releases_EachRaisingChanged() {
        var control = new RecordingMeteredControl();
        await using var service = new MeteredNetworkService(_source, control, pauseOnMetered: true);
        var changes = new List<bool>();
        service.Changed += (_, _) => changes.Add(service.IsMetered);
        await service.StartAsync();
        control.Clear();

        _source.Set(FakeConnectionCostSource.MeteredWifi());
        await service.EvaluateAsync();
        _source.Set(FakeConnectionCostSource.FreeWifi());
        await service.EvaluateAsync();

        control.Calls.Should().Equal("Hold", "Release");
        changes.Should().Equal(true, false);
    }

    [Fact]
    public async Task ACheckWhileStillMetered_DoesNotHoldAgain() {
        _source.Set(FakeConnectionCostSource.MeteredWifi());
        var control = new RecordingMeteredControl();
        await using var service = new MeteredNetworkService(_source, control, pauseOnMetered: true);
        await service.StartAsync();
        var changed = 0;
        service.Changed += (_, _) => changed++;

        _source.Set(FakeConnectionCostSource.Wifi(NetworkCostType.Variable));
        await service.EvaluateAsync();
        await service.EvaluateAsync();

        control.Calls.Should().Equal(["Hold"], "a torrent the user resumed on this network stays resumed");
        changed.Should().Be(0);
    }

    [Fact]
    public async Task AChangeEvent_ChecksAgain() {
        var control = new RecordingMeteredControl();
        await using var service = new MeteredNetworkService(_source, control, pauseOnMetered: true);
        var changed = new TaskCompletionSource();
        service.Changed += (_, _) => changed.TrySetResult();
        await service.StartAsync();

        _source.Change(FakeConnectionCostSource.MeteredWifi());

        await changed.Task.WaitAsync(EngineTestHost.WaitTimeout, TestContext.Current.CancellationToken);
        service.IsMetered.Should().BeTrue();
    }

    [Fact]
    public async Task WithTheSettingOff_AMeteredNetworkHoldsNothing() {
        _source.Set(FakeConnectionCostSource.MeteredWifi());
        var control = new RecordingMeteredControl();
        await using var service = new MeteredNetworkService(_source, control, pauseOnMetered: false);

        await service.StartAsync();
        _source.Set(FakeConnectionCostSource.FreeWifi());
        await service.EvaluateAsync();
        _source.Set(FakeConnectionCostSource.MeteredWifi());
        await service.EvaluateAsync();

        service.IsMetered.Should().BeTrue("the network is still metered, whatever the setting");
        control.Calls.Should().NotContain("Hold");
    }

    [Fact]
    public async Task TurningTheSettingOff_ReleasesEverything_AndOnAgainWhileMetered_Holds() {
        _source.Set(FakeConnectionCostSource.MeteredWifi());
        var control = new RecordingMeteredControl();
        await using var service = new MeteredNetworkService(_source, control, pauseOnMetered: true);
        await service.StartAsync();
        control.Clear();

        await service.ConfigureAsync(pauseOnMetered: false);
        await service.ConfigureAsync(pauseOnMetered: false);
        await service.ConfigureAsync(pauseOnMetered: true);

        control.Calls.Should().Equal("Release", "Hold");
        service.PausesOnMetered.Should().BeTrue();
    }

    [Fact]
    public async Task TurningTheSettingOnWhileUnmetered_HoldsNothing() {
        var control = new RecordingMeteredControl();
        await using var service = new MeteredNetworkService(_source, control, pauseOnMetered: false);
        await service.StartAsync();
        control.Clear();

        await service.ConfigureAsync(pauseOnMetered: true);

        control.Calls.Should().BeEmpty();
    }

    [Fact]
    public async Task NetworksThatCantBeRead_ChangeNothing() {
        _source.Set(FakeConnectionCostSource.MeteredWifi());
        var control = new RecordingMeteredControl();
        await using var service = new MeteredNetworkService(_source, control, pauseOnMetered: true);
        await service.StartAsync();
        control.Clear();

        _source.Failure = new InvalidOperationException("Windows can't say");
        await service.EvaluateAsync();

        service.IsMetered.Should().BeTrue();
        control.Calls.Should().BeEmpty();
    }

    [Fact]
    public async Task Metered_PausesTheRunningTorrents_AndUnmetered_ResumesThem() {
        var storage = _host.CreateStorage();
        var torrents = _host.CreateService(storage: storage);
        var first = await SeedingAsync(torrents, "First");
        var second = await SeedingAsync(torrents, "Second");
        await using var service = new MeteredNetworkService(_source, torrents, pauseOnMetered: true);
        await service.StartAsync();

        _source.Set(FakeConnectionCostSource.MeteredWifi());
        await service.EvaluateAsync();

        foreach (var id in new[] { first, second }) {
            torrents.EntryOf(id)!.Manager.State.Should().Be(TorrentState.Stopped);
            torrents.GetInfo(id)!.Status.Should().Be(TorrentStatus.PausedMetered);
            storage.Load().Single(torrent => torrent.Id == id).PausedByMetered.Should().BeTrue();
        }

        _source.Set(FakeConnectionCostSource.FreeWifi());
        await service.EvaluateAsync();

        await WaitForAsync(torrents, first, info => info.Status == TorrentStatus.Seeding);
        await WaitForAsync(torrents, second, info => info.Status == TorrentStatus.Seeding);
        storage.Load().Should().OnlyContain(torrent => !torrent.PausedByMetered);
    }

    [Fact]
    public async Task Metered_LeavesTheUsersPausesAlone() {
        var torrents = _host.CreateService();
        var paused = await SeedingAsync(torrents, "Paused");
        await torrents.PauseAsync(paused);
        await using var service = new MeteredNetworkService(_source, torrents, pauseOnMetered: true);
        await service.StartAsync();

        _source.Set(FakeConnectionCostSource.MeteredWifi());
        await service.EvaluateAsync();
        _source.Set(FakeConnectionCostSource.FreeWifi());
        await service.EvaluateAsync();
        await Task.Delay(300, TestContext.Current.CancellationToken);

        torrents.EntryOf(paused)!.PausedByMetered.Should().BeFalse();
        torrents.GetInfo(paused)!.Status.Should().Be(TorrentStatus.Paused);
        torrents.EntryOf(paused)!.Manager.State.Should().Be(TorrentState.Stopped);
    }

    [Fact]
    public async Task AHandResumeWhileMetered_Overrides_UntilTheNetworkChangesAgain() {
        var torrents = _host.CreateService();
        var id = await SeedingAsync(torrents, "Override");
        await using var service = new MeteredNetworkService(_source, torrents, pauseOnMetered: true);
        _source.Set(FakeConnectionCostSource.MeteredWifi());
        await service.StartAsync();
        torrents.GetInfo(id)!.Status.Should().Be(TorrentStatus.PausedMetered);

        (await torrents.ResumeAsync(id)).Should().Be(ResumeResult.Resumed);

        await WaitForAsync(torrents, id, info => info.Status == TorrentStatus.Seeding);
        torrents.EntryOf(id)!.PausedByMetered.Should().BeFalse();

        await service.EvaluateAsync();
        await Task.Delay(300, TestContext.Current.CancellationToken);
        torrents.GetInfo(id)!.Status.Should().Be(TorrentStatus.Seeding, "it isn't paused again on the same network");

        _source.Set(FakeConnectionCostSource.FreeWifi());
        await service.EvaluateAsync();
        _source.Set(FakeConnectionCostSource.MeteredWifi());
        await service.EvaluateAsync();

        torrents.GetInfo(id)!.Status.Should().Be(TorrentStatus.PausedMetered);
    }

    [Fact]
    public async Task ATorrentAddedWhileMetered_WaitsAsPausedMetered() {
        var torrents = _host.CreateService();
        await using var service = new MeteredNetworkService(_source, torrents, pauseOnMetered: true);
        _source.Set(FakeConnectionCostSource.MeteredWifi());
        await service.StartAsync();
        var torrent = await TestTorrents.CreateAsync(_host.Sources, "Late", ("l.bin", 20_000));

        await torrents.AddTorrentFileAsync(torrent.TorrentPath, torrent.SeedFolder);
        await Task.Delay(300, TestContext.Current.CancellationToken);

        torrents.EntryOf(torrent.Id)!.Manager.State.Should().Be(TorrentState.Stopped);
        torrents.GetInfo(torrent.Id)!.Status.Should().Be(TorrentStatus.PausedMetered);

        _source.Set(FakeConnectionCostSource.FreeWifi());
        await service.EvaluateAsync();

        await WaitForAsync(torrents, torrent.Id, info => info.Status == TorrentStatus.Seeding);
    }

    [Fact]
    public async Task TurningTheSettingOff_ResumesEveryMeteredTorrent() {
        var torrents = _host.CreateService();
        var id = await SeedingAsync(torrents, "SettingOff");
        await using var service = new MeteredNetworkService(_source, torrents, pauseOnMetered: true);
        _source.Set(FakeConnectionCostSource.MeteredWifi());
        await service.StartAsync();
        torrents.GetInfo(id)!.Status.Should().Be(TorrentStatus.PausedMetered);

        await service.ConfigureAsync(pauseOnMetered: false);

        await WaitForAsync(torrents, id, info => info.Status == TorrentStatus.Seeding);
        torrents.EntryOf(id)!.PausedByMetered.Should().BeFalse();
    }

    [Fact]
    public async Task VpnBackWhileStillMetered_KeepsItPaused() {
        var torrents = _host.CreateService();
        var id = await SeedingAsync(torrents, "Both");
        await using var service = new MeteredNetworkService(_source, torrents, pauseOnMetered: true);
        await service.StartAsync();

        // The VPN drops, then the connection turns metered.
        await torrents.StopForBlockAsync();
        _source.Set(FakeConnectionCostSource.MeteredWifi());
        await service.EvaluateAsync();

        torrents.EntryOf(id)!.Holds.Should().Be(TorrentHolds.Vpn | TorrentHolds.Metered);
        torrents.GetInfo(id)!.Status.Should().Be(TorrentStatus.BlockedByVpn);

        // The VPN comes back, with automatic resume.
        await torrents.RebindAsync(IPAddress.Loopback, null);
        await torrents.ResumeAfterBlockAsync();
        await Task.Delay(300, TestContext.Current.CancellationToken);

        torrents.EntryOf(id)!.Manager.State.Should().Be(TorrentState.Stopped);
        torrents.GetInfo(id)!.Status.Should().Be(TorrentStatus.PausedMetered);

        _source.Set(FakeConnectionCostSource.FreeWifi());
        await service.EvaluateAsync();

        await WaitForAsync(torrents, id, info => info.Status == TorrentStatus.Seeding);
    }

    [Fact]
    public async Task UnmeteredWhileStillBlocked_KeepsItBlocked() {
        var torrents = _host.CreateService();
        var id = await SeedingAsync(torrents, "StillBlocked");
        await using var service = new MeteredNetworkService(_source, torrents, pauseOnMetered: true);
        _source.Set(FakeConnectionCostSource.MeteredWifi());
        await service.StartAsync();
        await torrents.StopForBlockAsync();

        _source.Set(FakeConnectionCostSource.FreeWifi());
        await service.EvaluateAsync();
        await Task.Delay(300, TestContext.Current.CancellationToken);

        torrents.EntryOf(id)!.Holds.Should().Be(TorrentHolds.Vpn);
        torrents.EntryOf(id)!.Manager.State.Should().Be(TorrentState.Stopped);
        torrents.GetInfo(id)!.Status.Should().Be(TorrentStatus.BlockedByVpn);
    }

    /// <summary>Adds a complete torrent and waits until it seeds.</summary>
    private async Task<string> SeedingAsync(TorrentService service, string name) {
        var torrent = await TestTorrents.CreateAsync(_host.Sources, name, (name + ".bin", 20_000));
        await service.AddTorrentFileAsync(torrent.TorrentPath, torrent.SeedFolder);
        await WaitForAsync(service, torrent.Id, info => info.Status == TorrentStatus.Seeding);
        return torrent.Id;
    }

    private static Task<TorrentInfo> WaitForAsync(TorrentService service, string id, Func<TorrentInfo, bool> condition) =>
        EngineTestHost.WaitForAsync(service, id, condition);
}
