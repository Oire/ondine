using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using AwesomeAssertions;
using MonoTorrent;
using MonoTorrent.Trackers;
using Oire.Ondine.Engine;
using Oire.Ondine.Engine.Binding;

namespace Oire.Ondine.Tests.Engine.Binding;

/// <summary>
/// Every kind of engine traffic leaves from the address <see cref="BindAddress"/> gives: outgoing peers,
/// HTTP (trackers and web seeds) and UDP trackers. The positive tests bind to 127.0.0.2 and read the
/// source address loopback servers record; the negative tests bind to 127.0.0.1 and try to reach one of
/// the machine's own non-loopback addresses.
/// </summary>
/// <remarks>
/// These tests open real sockets, so they run on the runner's thread with their own timeouts, never
/// inside <c>Gui.Run</c>.
/// </remarks>
public sealed class BindingTests: IDisposable {
    private static readonly IPAddress Bound = IPAddress.Parse("127.0.0.2");
    private static readonly IPAddress Rebound = IPAddress.Parse("127.0.0.3");
    private static readonly TimeSpan AttemptTimeout = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan NegativeTimeout = TimeSpan.FromSeconds(2);

    /// <summary>The socket errors a bound socket may fail with when the destination is out of its reach.</summary>
    private static readonly SocketError[] UnreachableErrors = [
        SocketError.AddressNotAvailable,
        SocketError.NetworkUnreachable,
        SocketError.HostUnreachable,
    ];

    private readonly string _cacheDirectory = Path.Combine(Path.GetTempPath(), "OndineTests", Guid.NewGuid().ToString("N"));
    private readonly BindAddress _bindAddress = BindAddress.CreateFor(killSwitchEnabled: true);
    private readonly EngineBuilder _builder;
    private readonly Factories _factories;

    public BindingTests() {
        _builder = new EngineBuilder(_bindAddress, _cacheDirectory);
        _factories = _builder.CreateFactories();
    }

    public void Dispose() {
        _builder.Dispose();

        if (Directory.Exists(_cacheDirectory)) {
            Directory.Delete(_cacheDirectory, recursive: true);
        }
    }

    [Fact]
    public async Task BoundSocketConnector_ConnectsFromTheBoundAddress() {
        _bindAddress.SetBound(Bound, null);
        await using var servers = LoopbackServers.Start(IPAddress.Loopback);
        using var timeout = Timeout(AttemptTimeout);

        using var socket = await new BoundSocketConnector(_bindAddress)
            .ConnectAsync(new Uri($"ipv4://127.0.0.1:{servers.TcpPort}"), timeout.Token);
        var source = await servers.NextTcpSourceAsync(timeout.Token);

        source.Address.Should().Be(Bound);
        ((IPEndPoint)socket.LocalEndPoint!).Address.Should().Be(Bound);
    }

    [Fact]
    public async Task PeerConnectionFromTheEngineFactories_ConnectsFromTheBoundAddress() {
        _bindAddress.SetBound(Bound, null);
        await using var servers = LoopbackServers.Start(IPAddress.Loopback);
        using var timeout = Timeout(AttemptTimeout);

        using var connection = _factories.CreatePeerConnection(new Uri($"ipv4://127.0.0.1:{servers.TcpPort}"));
        connection.Should().NotBeNull();
        await connection!.ConnectAsync().AsTask().WaitAsync(timeout.Token);
        var source = await servers.NextTcpSourceAsync(timeout.Token);

        source.Address.Should().Be(Bound);
    }

    [Fact]
    public async Task HttpClientFromTheEngineFactories_ConnectsFromTheBoundAddress() {
        _bindAddress.SetBound(Bound, null);
        await using var servers = LoopbackServers.Start(IPAddress.Loopback);
        using var timeout = Timeout(AttemptTimeout);

        using var client = _factories.CreateHttpClient();
        using var response = await client.GetAsync(new Uri($"http://127.0.0.1:{servers.HttpPort}/"), timeout.Token);
        var source = await servers.NextHttpSourceAsync(timeout.Token);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        source.Address.Should().Be(Bound);
    }

    [Fact]
    public async Task HttpTrackerFromTheEngineFactories_AnnouncesFromTheBoundAddress() {
        _bindAddress.SetBound(Bound, null);
        await using var servers = LoopbackServers.Start(IPAddress.Loopback);
        using var timeout = Timeout(AttemptTimeout);

        var tracker = _factories.CreateTracker(new Uri($"http://127.0.0.1:{servers.HttpPort}/announce"));
        tracker.Should().NotBeNull();
        await tracker!.AnnounceAsync(AnnounceRequest(), timeout.Token).AsTask().WaitAsync(timeout.Token);
        var source = await servers.NextHttpSourceAsync(timeout.Token);

        source.Address.Should().Be(Bound);
    }

    [Fact]
    public async Task BoundUdpTrackerConnection_SendsFromTheBoundAddress() {
        _bindAddress.SetBound(Bound, null);
        await using var servers = LoopbackServers.Start(IPAddress.Loopback);
        using var timeout = Timeout(AttemptTimeout);
        var connection = new BoundUdpTrackerConnection(
            new Uri($"udp://127.0.0.1:{servers.UdpPort}/announce"), AddressFamily.InterNetwork, _bindAddress);

        var announce = connection.AnnounceAsync(AnnounceRequest(), timeout.Token).AsTask();
        var source = await servers.NextUdpSourceAsync(timeout.Token);
        await timeout.CancelAsync();
        var response = await announce;

        source.Address.Should().Be(Bound);
        response.State.Should().Be(TrackerState.Offline, "the test server never answers");
    }

    [Fact]
    public async Task UdpTrackerFromTheEngineFactories_SendsFromTheBoundAddress() {
        _bindAddress.SetBound(Bound, null);
        await using var servers = LoopbackServers.Start(IPAddress.Loopback);
        using var timeout = Timeout(AttemptTimeout);

        var tracker = _factories.CreateTracker(new Uri($"udp://127.0.0.1:{servers.UdpPort}/announce"));
        tracker.Should().NotBeNull();
        var announce = tracker!.AnnounceAsync(AnnounceRequest(), timeout.Token).AsTask();
        var source = await servers.NextUdpSourceAsync(timeout.Token);
        await timeout.CancelAsync();
        await announce;

        source.Address.Should().Be(Bound);
    }

    [Fact]
    public async Task HttpClient_AfterARebind_ConnectsFromTheNewAddress() {
        _bindAddress.SetBound(Bound, null);
        await using var servers = LoopbackServers.Start(IPAddress.Loopback);
        using var timeout = Timeout(AttemptTimeout);
        var url = new Uri($"http://127.0.0.1:{servers.HttpPort}/");
        var oldHandler = _builder.HttpHandlers.Current;

        using (var client = _factories.CreateHttpClient()) {
            using var response = await client.GetAsync(url, timeout.Token);
        }

        var first = await servers.NextHttpSourceAsync(timeout.Token);
        _bindAddress.SetBound(Rebound, null);

        using (var client = _factories.CreateHttpClient()) {
            using var response = await client.GetAsync(url, timeout.Token);
        }

        var second = await servers.NextHttpSourceAsync(timeout.Token);

        first.Address.Should().Be(Bound);
        second.Address.Should().Be(Rebound);
        _builder.HttpHandlers.Current.Should().NotBeSameAs(oldHandler, "every change swaps in a fresh handler");

        using var stale = new HttpClient(oldHandler, disposeHandler: false);
        var useStale = () => stale.GetAsync(url, timeout.Token);
        await useStale.Should().ThrowAsync<ObjectDisposedException>("the old handler and its pool are gone");
    }

    [Fact]
    public async Task Blocked_EveryConnectorThrowsWithoutOpeningASocket() {
        _bindAddress.SetBlocked();
        await using var servers = LoopbackServers.Start(IPAddress.Loopback);
        using var timeout = Timeout(AttemptTimeout);
        var udp = new BoundUdpTrackerConnection(
            new Uri($"udp://127.0.0.1:{servers.UdpPort}/announce"), AddressFamily.InterNetwork, _bindAddress);

        var tcp = async () => await new BoundSocketConnector(_bindAddress)
            .ConnectAsync(new Uri($"ipv4://127.0.0.1:{servers.TcpPort}"), timeout.Token);
        await tcp.Should().ThrowAsync<BindingUnavailableException>();

        using var client = _factories.CreateHttpClient();
        var http = () => client.GetAsync(new Uri($"http://127.0.0.1:{servers.HttpPort}/"), timeout.Token);
        (await http.Should().ThrowAsync<HttpRequestException>())
            .Which.InnerException.Should().BeOfType<BindingUnavailableException>();

        var createUdpClient = udp.CreateClient;
        createUdpClient.Should().Throw<BindingUnavailableException>();
        var response = await udp.AnnounceAsync(AnnounceRequest(), timeout.Token);
        response.State.Should().Be(TrackerState.Offline);
        response.FailureMessage.Should().Be(CaptureBlockedMessage());

        (await servers.UdpArrivesWithinAsync(TimeSpan.FromMilliseconds(500))).Should().BeFalse();
        servers.AnythingArrived.Should().BeFalse("nothing may be sent while blocked");
    }

    [Fact]
    public async Task BoundWithoutIPv6_IPv6ConnectionsThrow() {
        _bindAddress.SetBound(Bound, null);
        using var timeout = Timeout(AttemptTimeout);

        var connect = async () => await new BoundSocketConnector(_bindAddress)
            .ConnectAsync(new Uri("ipv6://[2001:db8::1]:6881"), timeout.Token);

        await connect.Should().ThrowAsync<BindingUnavailableException>();
    }

    [Fact]
    public async Task Tcp_BoundToLoopback_CannotReachTheMachinesOwnAddress() {
        var target = OwnNonLoopbackAddress();
        _bindAddress.SetBound(IPAddress.Loopback, null);
        await using var servers = LoopbackServers.Start(IPAddress.Any);

        using (var control = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp)) {
            using var controlTimeout = Timeout(NegativeTimeout);
            await control.ConnectAsync(target, servers.TcpPort, controlTimeout.Token);
        }

        using var timeout = Timeout(NegativeTimeout);
        Socket? leaked = null;

        try {
            leaked = await new BoundSocketConnector(_bindAddress)
                .ConnectAsync(new Uri($"ipv4://{target}:{servers.TcpPort}"), timeout.Token);
        } catch (SocketException ex) {
            UnreachableErrors.Should().Contain(ex.SocketErrorCode);
            return;
        }

        leaked.Dispose();
        Assert.Skip(LocalDelivery);
    }

    [Fact]
    public async Task Http_BoundToLoopback_CannotReachTheMachinesOwnAddress() {
        var target = OwnNonLoopbackAddress();
        _bindAddress.SetBound(IPAddress.Loopback, null);
        await using var servers = LoopbackServers.Start(IPAddress.Any);
        var url = new Uri($"http://{target}:{servers.HttpPort}/");

        using (var control = new HttpClient(new SocketsHttpHandler { UseProxy = false })) {
            using var controlTimeout = Timeout(NegativeTimeout);
            using var controlResponse = await control.GetAsync(url, controlTimeout.Token);
            controlResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        }

        using var timeout = Timeout(NegativeTimeout);
        using var client = _factories.CreateHttpClient();

        try {
            using var response = await client.GetAsync(url, timeout.Token);
        } catch (HttpRequestException ex) {
            ex.InnerException.Should().BeOfType<SocketException>()
                .Which.SocketErrorCode.Should().BeOneOf(UnreachableErrors);
            return;
        }

        Assert.Skip(LocalDelivery);
    }

    [Fact]
    public async Task Udp_BoundToLoopback_CannotReachTheMachinesOwnAddress() {
        var target = OwnNonLoopbackAddress();
        _bindAddress.SetBound(IPAddress.Loopback, null);
        await using var servers = LoopbackServers.Start(IPAddress.Any);

        using (var control = new UdpClient(AddressFamily.InterNetwork)) {
            await control.SendAsync(new byte[16], new IPEndPoint(target, servers.UdpPort), TestContext.Current.CancellationToken);
            (await servers.UdpArrivesWithinAsync(NegativeTimeout)).Should().BeTrue("an unbound socket reaches it");
            using var drain = Timeout(NegativeTimeout);
            await servers.NextUdpSourceAsync(drain.Token);
        }

        using var timeout = Timeout(NegativeTimeout);
        var connection = new BoundUdpTrackerConnection(
            new Uri($"udp://{target}:{servers.UdpPort}/announce"), AddressFamily.InterNetwork, _bindAddress);

        // The socket the connection sends its datagrams from, sending one for real: a test that sent nothing
        // would prove nothing about the binding.
        using (var client = connection.CreateClient()) {
            ((IPEndPoint)client.Client.LocalEndPoint!).Address.Should().Be(IPAddress.Loopback);

            try {
                var sent = await client.SendAsync(new byte[16], new IPEndPoint(target, servers.UdpPort), timeout.Token);
                sent.Should().Be(16, "the datagram was handed to Windows");
            } catch (SocketException ex) {
                UnreachableErrors.Should().Contain(ex.SocketErrorCode);
            }
        }

        var arrived = await servers.UdpArrivesWithinAsync(NegativeTimeout);
        if (arrived) {
            Assert.Skip(LocalDelivery);
        }

        // And the connection's own announce, which goes the same way, fails rather than reaching the tracker.
        var announce = await connection.AnnounceAsync(AnnounceRequest(), timeout.Token);
        announce.State.Should().NotBe(TrackerState.Ok);
        (await servers.UdpArrivesWithinAsync(TimeSpan.FromMilliseconds(200))).Should().BeFalse();
    }

    private const string LocalDelivery =
        "Windows delivered traffic from 127.0.0.1 to the machine's own address internally. That is local " +
        "delivery, not a leak; the positive tests, which read the recorded source address, are the proof.";

    private static string CaptureBlockedMessage() {
        var blocked = BindAddress.CreateFor(killSwitchEnabled: true);

        try {
            blocked.For(AddressFamily.InterNetwork);
        } catch (BindingUnavailableException ex) {
            return ex.Message;
        }

        throw new InvalidOperationException("A blocked bind address gave an address.");
    }

    private static AnnounceRequest AnnounceRequest() =>
        new(InfoHashes.FromV1(new InfoHash(new byte[20])));

    private static CancellationTokenSource Timeout(TimeSpan timeout) {
        var source = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        source.CancelAfter(timeout);
        return source;
    }

    /// <summary>One of the machine's own IPv4 addresses that isn't loopback; the test is skipped without one.</summary>
    private static IPAddress OwnNonLoopbackAddress() {
        var address = NetworkInterface.GetAllNetworkInterfaces()
            .Where(adapter => adapter.OperationalStatus == OperationalStatus.Up
                && adapter.NetworkInterfaceType != NetworkInterfaceType.Loopback)
            .SelectMany(adapter => adapter.GetIPProperties().UnicastAddresses)
            .Select(unicast => unicast.Address)
            .FirstOrDefault(candidate => candidate.AddressFamily == AddressFamily.InterNetwork
                && !IPAddress.IsLoopback(candidate));

        if (address is null) {
            Assert.Skip("This machine has no non-loopback IPv4 address to test against.");
        }

        return address;
    }
}
