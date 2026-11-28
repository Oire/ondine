using NetSparkleUpdater.Downloaders;
using Oire.Ondine.Engine.Binding;

namespace Oire.Ondine.Services;

/// <summary>
/// Reads the appcast and its signature over HTTPS as NetSparkle's own downloader does, but from the address
/// <see cref="BindAddress"/> gives at the moment of connecting, as the torrents' connections are: through the VPN
/// adapter with the kill switch on, and not at all while it's blocking. A change of that address closes a read
/// still running (<see cref="UpdateConnectionTracker"/>).
/// </summary>
internal sealed class BoundAppCastDownloader(UpdateConnectionTracker connections)
    : WebRequestAppCastDataDownloader(new SparkleLogWriter()) {
    private readonly UpdateConnectionTracker _connections =
        connections ?? throw new ArgumentNullException(nameof(connections));

    protected override HttpClient CreateHttpClient() => CreateHttpClient(null);

    // NetSparkle calls this one itself, with a handler of its own that would connect from any address: that one is
    // left unused.
    protected override HttpClient CreateHttpClient(HttpClientHandler? handler) => _connections.CreateClient();
}
