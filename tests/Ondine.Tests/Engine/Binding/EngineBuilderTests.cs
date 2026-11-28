using System.Net;
using System.Net.Sockets;
using AwesomeAssertions;
using Oire.Ondine.Engine;
using Oire.Ondine.Engine.Binding;

namespace Oire.Ondine.Tests.Engine.Binding;

/// <summary>
/// The settings and factories <see cref="EngineBuilder"/> makes follow <see cref="BindAddress"/>, and
/// <see cref="BindAddress"/> accepts only addresses it is safe to bind to. Nothing here opens a socket.
/// </summary>
public sealed class EngineBuilderTests: IDisposable {
    private const int Port = 51413;
    private static readonly IPAddress VpnIPv4 = IPAddress.Parse("10.64.0.2");
    private static readonly IPAddress GlobalIPv6 = IPAddress.Parse("2001:db8::1");
    private static readonly EngineOptions Options = new() { Port = Port };

    private readonly string _cacheDirectory = Path.Combine(Path.GetTempPath(), "OndineTests", Guid.NewGuid().ToString("N"));
    private readonly List<EngineBuilder> _builders = [];

    public void Dispose() {
        foreach (var builder in _builders) {
            builder.Dispose();
        }

        if (Directory.Exists(_cacheDirectory)) {
            Directory.Delete(_cacheDirectory, recursive: true);
        }
    }

    [Fact]
    public void CreateFor_StartsBlockedWithTheKillSwitchOnAndAnyWithItOff() {
        BindAddress.CreateFor(killSwitchEnabled: true).Mode.Should().Be(BindMode.Blocked);
        BindAddress.CreateFor(killSwitchEnabled: false).Mode.Should().Be(BindMode.Any);
    }

    [Fact]
    public void For_InAnyMode_IsTheWildcardOfEachFamily() {
        var bindAddress = BindAddress.CreateFor(killSwitchEnabled: false);

        bindAddress.For(AddressFamily.InterNetwork).Should().Be(IPAddress.Any);
        bindAddress.For(AddressFamily.InterNetworkV6).Should().Be(IPAddress.IPv6Any);
    }

    [Fact]
    public void For_WhileBlocked_Throws() {
        var bindAddress = BindAddress.CreateFor(killSwitchEnabled: true);

        var ipv4 = () => bindAddress.For(AddressFamily.InterNetwork);
        var ipv6 = () => bindAddress.For(AddressFamily.InterNetworkV6);

        ipv4.Should().Throw<BindingUnavailableException>();
        ipv6.Should().Throw<BindingUnavailableException>();
    }

    [Fact]
    public void BoundWithoutIPv6_HasNoIPv6EntriesAndIPv6Throws() {
        var bindAddress = Bound(VpnIPv4, null);
        var settings = Builder(bindAddress).CreateSettings(Options);

        settings.ListenEndPoints.Keys.Should().BeEquivalentTo(["ipv4"]);
        settings.ListenEndPoints["ipv4"].Should().Be(new IPEndPoint(VpnIPv4, Port));
        settings.DhtEndPoint.Should().Be(new IPEndPoint(VpnIPv4, Port));
        var ipv6 = () => bindAddress.For(AddressFamily.InterNetworkV6);
        ipv6.Should().Throw<BindingUnavailableException>();
    }

    [Fact]
    public void BoundWithAGlobalIPv6Address_UsesItForIPv6() {
        var bindAddress = Bound(VpnIPv4, GlobalIPv6);
        var settings = Builder(bindAddress).CreateSettings(Options);

        bindAddress.For(AddressFamily.InterNetworkV6).Should().Be(GlobalIPv6);
        bindAddress.For(AddressFamily.InterNetwork).Should().Be(VpnIPv4);
        settings.ListenEndPoints["ipv6"].Should().Be(new IPEndPoint(GlobalIPv6, Port));
    }

    [Theory]
    [InlineData("fd00::1")]
    [InlineData("fd7a:115c:a1e0::5")]
    [InlineData("fc00::1")]
    public void BoundWithAUniqueLocalIPv6Address_UsesItForIPv6(string address) {
        var uniqueLocal = IPAddress.Parse(address);
        var bindAddress = Bound(VpnIPv4, uniqueLocal);
        var settings = Builder(bindAddress).CreateSettings(Options);

        bindAddress.Mode.Should().Be(BindMode.Bound);
        bindAddress.For(AddressFamily.InterNetworkV6).Should().Be(uniqueLocal);
        settings.ListenEndPoints["ipv6"].Should().Be(new IPEndPoint(uniqueLocal, Port));
    }

    [Theory]
    [InlineData("fe80::1", "link-local")]
    [InlineData("febf::1", "link-local")]
    [InlineData("::1", "loopback")]
    [InlineData("::", "unspecified")]
    [InlineData("ff02::1", "multicast")]
    [InlineData("fe00::1", "reserved")]
    [InlineData("10.64.0.3", "IPv4")]
    public void SetBound_RefusesAnIPv6AddressThatIsNeitherGlobalUnicastNorUniqueLocal(string address, string kind) {
        var bindAddress = BindAddress.CreateFor(killSwitchEnabled: true);

        var bind = () => bindAddress.SetBound(VpnIPv4, IPAddress.Parse(address));

        bind.Should().Throw<ArgumentException>(kind + " addresses are never bound").WithParameterName("ipv6");
        bindAddress.Mode.Should().Be(BindMode.Blocked);
    }

    [Theory]
    [InlineData("0.0.0.0")]
    [InlineData("255.255.255.255")]
    [InlineData("224.0.0.1")]
    [InlineData("2001:db8::2")]
    public void SetBound_RefusesAnIPv4AddressThatCannotBeBoundOnPurpose(string address) {
        var bindAddress = BindAddress.CreateFor(killSwitchEnabled: true);

        var bind = () => bindAddress.SetBound(IPAddress.Parse(address), null);

        bind.Should().Throw<ArgumentException>().WithParameterName("ipv4");
        bindAddress.Mode.Should().Be(BindMode.Blocked);
    }

    [Fact]
    public void Blocked_SettingsHaveNoListenEndPointsAndNoDht() {
        var settings = Builder(BindAddress.CreateFor(killSwitchEnabled: true)).CreateSettings(Options);

        settings.ListenEndPoints.Should().BeEmpty();
        settings.DhtEndPoint.Should().BeNull();
    }

    [Fact]
    public void Any_SettingsListenOnTheWildcardAddress() {
        var settings = Builder(BindAddress.CreateFor(killSwitchEnabled: false)).CreateSettings(Options);

        settings.ListenEndPoints["ipv4"].Should().Be(new IPEndPoint(IPAddress.Any, Port));
        settings.DhtEndPoint.Should().Be(new IPEndPoint(IPAddress.Any, Port));
    }

    [Fact]
    public void EnableDhtOff_HasNoDhtEndPoint() {
        var settings = Builder(Bound(VpnIPv4, null)).CreateSettings(Options with { EnableDht = false });

        settings.DhtEndPoint.Should().BeNull();
        settings.ListenEndPoints.Should().ContainKey("ipv4");
    }

    [Fact]
    public void CreateSettings_CarriesTheOptions() {
        var options = new EngineOptions {
            Port = Port,
            MaximumConnections = 50,
            MaximumDownloadRate = 1024,
            MaximumUploadRate = 2048,
        };

        var settings = Builder(BindAddress.CreateFor(killSwitchEnabled: false)).CreateSettings(options);

        settings.MaximumConnections.Should().Be(50);
        settings.MaximumDownloadRate.Should().Be(1024);
        settings.MaximumUploadRate.Should().Be(2048);
        settings.CacheDirectory.Should().Be(Path.GetFullPath(_cacheDirectory));
    }

    [Theory]
    [InlineData(nameof(BindMode.Any))]
    [InlineData(nameof(BindMode.Bound))]
    [InlineData(nameof(BindMode.Blocked))]
    public void PortForwardingAndLocalPeerDiscovery_AreAlwaysOff(string modeName) {
        var mode = Enum.Parse<BindMode>(modeName);
        var bindAddress = BindAddress.CreateFor(killSwitchEnabled: mode != BindMode.Any);

        if (mode == BindMode.Bound) {
            bindAddress.SetBound(VpnIPv4, null);
        }

        var builder = Builder(bindAddress);
        var settings = builder.CreateSettings(Options);
        var factories = builder.CreateFactories();

        settings.AllowPortForwarding.Should().BeFalse();
        settings.AllowLocalPeerDiscovery.Should().BeFalse();
        factories.CreatePortForwarder().Should().BeOfType<NullPortForwarder>();
        factories.CreateLocalPeerDiscovery().Should().BeOfType<NullLocalPeerDiscovery>();
    }

    [Fact]
    public void ThePieceWriter_CreatesEachFileBeforeWritingToIt() {
        var builder = Builder(BindAddress.CreateFor(killSwitchEnabled: false));

        using var writer = builder.CreateFactories().CreatePieceWriter(maxOpenFiles: 10);

        writer.Should().BeOfType<FileCreatingPieceWriter>();
        writer.MaximumOpenFiles.Should().Be(10);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Build_PreallocatesFilesOnlyWithReserveDiskSpaceOn(bool reserve) {
        var builder = Builder(BindAddress.CreateFor(killSwitchEnabled: true));
        builder.PreallocateFiles = !reserve;

        using var engine = builder.Build(Options with { ReserveDiskSpace = reserve });

        builder.PreallocateFiles.Should().Be(reserve);
        engine.Settings.FileCreationOptions.Should().Be(
            MonoTorrent.PieceWriter.FileCreationOptions.PreferSparse,
            "MonoTorrent's own option only reaches zero-length files, so it's left at its default"
        );
    }

    [Fact]
    public void CreateSettings_FollowsARebindAndKeepsTheOtherSettings() {
        // What every rebind and settings change hands ClientEngine.UpdateSettingsAsync.
        var bindAddress = BindAddress.CreateFor(killSwitchEnabled: true);
        var builder = Builder(bindAddress);
        var options = Options with { MaximumConnections = 42 };
        builder.CreateSettings(options).ListenEndPoints.Should().BeEmpty();

        bindAddress.SetBound(VpnIPv4, null);
        var bound = builder.CreateSettings(options);

        bound.ListenEndPoints["ipv4"].Should().Be(new IPEndPoint(VpnIPv4, Port));
        bound.DhtEndPoint.Should().Be(new IPEndPoint(VpnIPv4, Port));
        bound.MaximumConnections.Should().Be(42);

        bindAddress.SetBlocked();
        var blockedAgain = builder.CreateSettings(options);

        blockedAgain.ListenEndPoints.Should().BeEmpty();
        blockedAgain.DhtEndPoint.Should().BeNull();
    }

    [Fact]
    public void Build_WhileBlocked_GivesAnEngineWithNoListener() {
        var builder = Builder(BindAddress.CreateFor(killSwitchEnabled: true));

        using var engine = builder.Build(Options);

        engine.PeerListeners.Should().BeEmpty();
        engine.Settings.DhtEndPoint.Should().BeNull();
    }

    [Fact]
    public void Changed_IsRaisedOnceForEachRealChange() {
        var bindAddress = BindAddress.CreateFor(killSwitchEnabled: true);
        var changes = 0;
        bindAddress.Changed += (_, _) => changes++;

        bindAddress.SetBound(VpnIPv4, null);
        bindAddress.SetBound(VpnIPv4, null);
        bindAddress.SetBound(VpnIPv4, GlobalIPv6);
        bindAddress.SetBlocked();
        bindAddress.SetBlocked();
        bindAddress.SetAny();

        changes.Should().Be(4);
    }

    [Fact]
    public void HttpHandlers_AreSwappedOnEveryChange() {
        var bindAddress = BindAddress.CreateFor(killSwitchEnabled: true);
        var builder = Builder(bindAddress);
        var blocked = builder.HttpHandlers.Current;

        bindAddress.SetBound(VpnIPv4, null);
        var bound = builder.HttpHandlers.Current;
        bindAddress.SetAny();

        bound.Should().NotBeSameAs(blocked);
        builder.HttpHandlers.Current.Should().NotBeSameAs(bound);
        builder.HttpHandlers.For(AddressFamily.InterNetwork).Should().NotBeSameAs(builder.HttpHandlers.Current);
    }

    private static BindAddress Bound(IPAddress ipv4, IPAddress? ipv6) {
        var bindAddress = BindAddress.CreateFor(killSwitchEnabled: true);
        bindAddress.SetBound(ipv4, ipv6);
        return bindAddress;
    }

    private EngineBuilder Builder(BindAddress bindAddress) {
        var builder = new EngineBuilder(bindAddress, _cacheDirectory);
        _builders.Add(builder);
        return builder;
    }
}
