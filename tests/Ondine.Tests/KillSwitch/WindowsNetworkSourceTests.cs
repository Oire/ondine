using System.Net;
using System.Net.NetworkInformation;
using AwesomeAssertions;
using Oire.Ondine.KillSwitch;

namespace Oire.Ondine.Tests.KillSwitch;

public sealed class WindowsNetworkSourceTests {
    [Fact]
    public void ChooseIPv6_PrefersGlobalUnicastToUniqueLocal() {
        var chosen = WindowsNetworkSource.ChooseIPv6([
            (IPAddress.Parse("fe80::1"), SuffixOrigin.LinkLayerAddress),
            (IPAddress.Parse("fd00::5"), SuffixOrigin.Manual),
            (IPAddress.Parse("2001:db8::5"), SuffixOrigin.Manual),
        ]);

        chosen.Should().Be(IPAddress.Parse("2001:db8::5"));
    }

    [Fact]
    public void ChooseIPv6_TakesAUniqueLocalAddressWhenThereIsNoGlobalOne() {
        var chosen = WindowsNetworkSource.ChooseIPv6([
            (IPAddress.Parse("fe80::1"), SuffixOrigin.LinkLayerAddress),
            (IPAddress.Parse("fd7a:115c:a1e0::5"), SuffixOrigin.Manual),
        ]);

        chosen.Should().Be(IPAddress.Parse("fd7a:115c:a1e0::5"));
    }

    [Fact]
    public void ChooseIPv6_SkipsTemporaryAddresses() {
        var chosen = WindowsNetworkSource.ChooseIPv6([
            (IPAddress.Parse("2001:db8::abcd"), SuffixOrigin.Random),
            (IPAddress.Parse("2001:db8::1"), SuffixOrigin.OriginDhcp),
        ]);

        chosen.Should().Be(IPAddress.Parse("2001:db8::1"));
        WindowsNetworkSource.ChooseIPv6([(IPAddress.Parse("2001:db8::abcd"), SuffixOrigin.Random)]).Should().BeNull();
    }

    [Theory]
    [InlineData("fe80::1")]
    [InlineData("::1")]
    [InlineData("ff02::1")]
    public void ChooseIPv6_NeverTakesLinkLocalLoopbackOrMulticast(string address) {
        WindowsNetworkSource.ChooseIPv6([(IPAddress.Parse(address), SuffixOrigin.Manual)]).Should().BeNull();
    }

    [Fact]
    public void ChooseIPv4_SkipsTheLinkLocalAddressWindowsGivesAnAdapterWithoutOne() {
        WindowsNetworkSource.ChooseIPv4([IPAddress.Parse("169.254.10.20"), IPAddress.Parse("10.64.0.2")])
            .Should().Be(IPAddress.Parse("10.64.0.2"));
        WindowsNetworkSource.ChooseIPv4([IPAddress.Parse("169.254.10.20")]).Should().BeNull();
        WindowsNetworkSource.ChooseIPv4([IPAddress.Parse("2001:db8::1")]).Should().BeNull();
    }

    [Fact]
    public void ChooseAddresses_SplitsTheFamilies() {
        var (ipv4, ipv6) = WindowsNetworkSource.ChooseAddresses([
            (IPAddress.Parse("fd00::2"), SuffixOrigin.Manual),
            (IPAddress.Parse("10.64.0.2"), SuffixOrigin.Manual),
        ]);

        ipv4.Should().Be(IPAddress.Parse("10.64.0.2"));
        ipv6.Should().Be(IPAddress.Parse("fd00::2"));
    }

    [Fact]
    public void GetAdapters_ListsTheLoopbackAdapterMarkedAsSuch() {
        using var source = new WindowsNetworkSource();

        var adapters = source.GetAdapters();

        var loopback = adapters.Should().Contain(adapter => adapter.IsLoopback).Which;
        loopback.IPv4.Should().Be(IPAddress.Loopback);
        loopback.IPv6.Should().BeNull("::1 is neither global unicast nor unique-local");
        adapters.Should().AllSatisfy(adapter => {
            adapter.Name.Should().NotBeNullOrEmpty();
            adapter.Id.Should().NotBeNullOrEmpty();
        });
    }

    [Fact]
    public void TheInterfaceTable_IsReadAtTheRightPlaces_ItsAliasesMatchDotNetsNames() {
        var rows = InterfaceTable.Read();
        var interfaces = NetworkInterface.GetAllNetworkInterfaces();

        rows.Should().NotBeEmpty();
        interfaces.Should().NotBeEmpty();
        foreach (var networkInterface in interfaces) {
            // Every interface .NET lists is in Windows' table, under the same name.
            Guid.TryParse(networkInterface.Id, out var id).Should().BeTrue(networkInterface.Id);
            rows.Should().ContainKey(id).WhoseValue.Alias.Should().Be(networkInterface.Name);
        }
    }

    [Fact]
    public void GetAdapters_LeavesOutTheFilterDriversEntries_AndKeepsTheRest() {
        using var source = new WindowsNetworkSource();
        var filters = InterfaceTable.FilterIds();
        var dotNet = NetworkInterface.GetAllNetworkInterfaces();

        var adapters = source.GetAdapters();

        adapters.Should().NotContain(adapter => WindowsNetworkSource.IsFilter(adapter.Id, filters));
        adapters.Should().NotContain(static adapter => adapter.Name.EndsWith("LightWeight Filter-0000",
            StringComparison.Ordinal) || adapter.Name.EndsWith("QoS Packet Scheduler-0000", StringComparison.Ordinal));
        adapters.Should().HaveCount(dotNet.Count(networkInterface => !WindowsNetworkSource.IsFilter(networkInterface.Id,
            filters)), "every interface that isn't a filter driver's entry stays");

        // Each filter entry .NET lists is one of a real adapter's, with its "-0000" ending.
        dotNet.Where(networkInterface => WindowsNetworkSource.IsFilter(networkInterface.Id, filters))
            .Should().AllSatisfy(static networkInterface => networkInterface.Name.Should().MatchRegex(@"-\d{4}$"));
    }

    [Fact]
    public void IsFilter_ReadsTheIdWithItsBraces_AndRefusesAnIdThatIsNoGuid() {
        var id = Guid.NewGuid();
        HashSet<Guid> filters = [id];

        WindowsNetworkSource.IsFilter("{" + id.ToString().ToUpperInvariant() + "}", filters).Should().BeTrue();
        WindowsNetworkSource.IsFilter("{" + Guid.NewGuid() + "}", filters).Should().BeFalse();
        WindowsNetworkSource.IsFilter("not a guid", filters).Should().BeFalse();
        WindowsNetworkSource.IsFilter("{" + id + "}", new HashSet<Guid>()).Should().BeFalse();
    }
}
