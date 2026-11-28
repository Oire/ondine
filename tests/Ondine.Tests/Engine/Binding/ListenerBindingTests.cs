using System.Net;
using System.Net.NetworkInformation;
using AwesomeAssertions;
using Oire.Ondine.Engine;

namespace Oire.Ondine.Tests.Engine.Binding;

/// <summary>
/// The incoming listener of a running engine, read back from Windows' own table of listening sockets rather than
/// from the engine's settings: bound to the bind address, and to the new one after a rebind, never to any address.
/// </summary>
/// <remarks>
/// DHT stays off: its socket opens only while a torrent runs, and DHT would then ask the public bootstrap routers
/// for nodes. The settings tests cover its endpoint, and <see cref="BindingTests"/> the sockets that send.
/// </remarks>
public sealed class ListenerBindingTests: IAsyncLifetime {
    private static readonly IPAddress Rebound = IPAddress.Parse("127.0.0.2");

    private readonly EngineTestHost _host = new();

    public ValueTask InitializeAsync() => ValueTask.CompletedTask;

    public ValueTask DisposeAsync() => _host.DisposeAsync();

    [Fact]
    public async Task TheListener_IsBoundToTheBindAddress_AndFollowsARebind() {
        var port = EngineTestHost.FreePort();
        var service = _host.CreateService(EngineTestHost.TestOptions with { Port = port });
        var torrent = await TestTorrents.CreateAsync(_host.Sources, "Listening", ("l.bin", 20_000));
        await service.AddTorrentFileAsync(torrent.TorrentPath, torrent.SeedFolder);
        await EngineTestHost.WaitForAsync(service, torrent.Id, info => info.Status == TorrentStatus.Seeding);

        (await ListenersOnAsync(port, address => address.Equals(IPAddress.Loopback)))
            .Should().Equal([IPAddress.Loopback], "the listener is bound to the bind address only");

        // The kill switch's way: stop, rebind, resume.
        await service.StopForBlockAsync();
        await service.RebindAsync(Rebound, null);
        await service.ResumeAfterBlockAsync();
        await EngineTestHost.WaitForAsync(service, torrent.Id, info => info.Status == TorrentStatus.Seeding);

        (await ListenersOnAsync(port, address => address.Equals(Rebound)))
            .Should().Equal([Rebound], "the old listener is gone and the new one is on the new address");
    }

    /// <summary>
    /// The addresses Windows has a TCP listener on at <paramref name="port"/>, once <paramref name="ready"/> says one
    /// of them is the one expected; the engine starts its listener on its own task.
    /// </summary>
    private static async Task<IPAddress[]> ListenersOnAsync(int port, Func<IPAddress, bool> ready) {
        using var timeout = new CancellationTokenSource(EngineTestHost.WaitTimeout);
        IPAddress[] addresses = [];

        try {
            while (true) {
                addresses = [
                    .. IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners()
                        .Where(endPoint => endPoint.Port == port)
                        .Select(static endPoint => endPoint.Address)
                        .Distinct(),
                ];

                if (addresses.Length == 1 && ready(addresses[0])) {
                    return addresses;
                }

                await Task.Delay(50, timeout.Token);
            }
        } catch (OperationCanceledException) {
            return addresses;
        }
    }
}
