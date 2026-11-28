using System.Net.Sockets;
using NetSparkleUpdater.Downloaders;
using Oire.Ondine.Engine.Binding;

namespace Oire.Ondine.Services;

/// <summary>
/// Reads the appcast and its signature over HTTPS as NetSparkle's own downloader does, but from the address
/// <see cref="BindAddress"/> gives at the moment of connecting, as the torrents' connections are: through the VPN
/// adapter with the kill switch on, and not at all while it's blocking.
/// </summary>
internal sealed class BoundAppCastDownloader(BindAddress bindAddress)
    : WebRequestAppCastDataDownloader(new SparkleLogWriter()) {
    private readonly BindAddress _bindAddress = bindAddress ?? throw new ArgumentNullException(nameof(bindAddress));

    protected override HttpClient CreateHttpClient() => CreateHttpClient(null);

    // NetSparkle calls this one itself, with a handler of its own that would connect from any address: that one is
    // left unused.
    protected override HttpClient CreateHttpClient(HttpClientHandler? handler) =>
        new(HttpHandlerHolder.CreateHandler(_bindAddress, AddressFamily.Unspecified), disposeHandler: true);
}
