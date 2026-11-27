using System.Net;
using System.Net.Sockets;
using MonoTorrent;
using MonoTorrent.Client;
using MonoTorrent.Connections.Peer;
using MonoTorrent.Connections.Tracker;
using MonoTorrent.PieceWriter;
using MonoTorrent.Trackers;
using Oire.Ondine.Engine.Binding;
using App = Oire.Ondine.Utils.Constants.App;

namespace Oire.Ondine.Engine;

/// <summary>
/// Builds MonoTorrent's engine settings and factories so that every socket the engine opens goes
/// through <see cref="BindAddress"/>: the listener and DHT through their endpoints, outgoing peers,
/// HTTP and UDP trackers and web seeds through creators that read the address at call time.
/// </summary>
/// <remarks>
/// MonoTorrent's <see cref="Factories"/> are fixed when the <see cref="ClientEngine"/> is built, so no
/// creator here captures an address: each one asks <see cref="BindAddress"/> when it opens a socket.
/// UPnP, NAT-PMP and local peer discovery are always off, whatever the kill switch setting.
/// </remarks>
internal sealed class EngineBuilder: IDisposable {
    /// <summary>How long one tracker or web seed request may take, as MonoTorrent's own client has it.</summary>
    internal static readonly TimeSpan HttpTimeout = TimeSpan.FromSeconds(30);

    private readonly string _cacheDirectory;
    private readonly string _userAgent;
    private volatile bool _preallocateFiles;

    /// <param name="bindAddress">The address every socket binds to; the kill switch changes it.</param>
    /// <param name="cacheDirectory">Where MonoTorrent keeps metadata, fast-resume data and the DHT cache.</param>
    public EngineBuilder(BindAddress bindAddress, string cacheDirectory) {
        BindAddress = bindAddress ?? throw new ArgumentNullException(nameof(bindAddress));
        ArgumentException.ThrowIfNullOrEmpty(cacheDirectory);
        _cacheDirectory = cacheDirectory;
        HttpHandlers = new HttpHandlerHolder(bindAddress);
        _userAgent = $"{App.Name}/{typeof(EngineBuilder).Assembly.GetName().Version}";
    }

    /// <summary>The address every socket binds to.</summary>
    public BindAddress BindAddress { get; }

    /// <summary>The HTTP handlers behind every tracker and web seed request.</summary>
    public HttpHandlerHolder HttpHandlers { get; }

    /// <summary>
    /// Whether each data file the engine creates from now on takes its full size on disk at once, as
    /// "Reserve disk space when adding" asks, so a torrent that fit when it was checked can't run out of space
    /// halfway. Off, files are sparse and grow as they're written. The piece writer reads it as it creates each
    /// file, so a change applies to the next file without rebuilding the engine.
    /// </summary>
    /// <remarks>
    /// MonoTorrent's own <see cref="EngineSettings.FileCreationOptions"/> isn't used: in this build it only
    /// reaches files of zero length, and <see cref="DiskWriter"/> makes every other file sparse.
    /// <see cref="FileCreatingPieceWriter"/> does the preallocation.
    /// </remarks>
    public bool PreallocateFiles {
        get => _preallocateFiles;
        set => _preallocateFiles = value;
    }

    /// <summary>
    /// A new engine with <see cref="CreateSettings"/> and <see cref="CreateFactories"/>, preallocating files as
    /// <see cref="EngineOptions.ReserveDiskSpace"/> says.
    /// </summary>
    public ClientEngine Build(EngineOptions options) {
        ArgumentNullException.ThrowIfNull(options);
        PreallocateFiles = options.ReserveDiskSpace;
        return new ClientEngine(CreateSettings(options), CreateFactories());
    }

    /// <summary>The engine settings for <paramref name="options"/> and the current bind address.</summary>
    public EngineSettings CreateSettings(EngineOptions options) {
        ArgumentNullException.ThrowIfNull(options);
        var builder = new EngineSettingsBuilder {
            CacheDirectory = _cacheDirectory,
            MaximumConnections = options.MaximumConnections,
            MaximumDownloadRate = options.MaximumDownloadRate,
            MaximumUploadRate = options.MaximumUploadRate,
        };

        return Finish(builder, options);
    }

    /// <summary>
    /// <paramref name="current"/> with the listener and DHT endpoints recomputed from
    /// <paramref name="options"/> and the current bind address, for
    /// <see cref="ClientEngine.UpdateSettingsAsync"/> after a rebind or a port change.
    /// </summary>
    public EngineSettings ToListenSettings(EngineSettings current, EngineOptions options) {
        ArgumentNullException.ThrowIfNull(current);
        ArgumentNullException.ThrowIfNull(options);

        return Finish(new EngineSettingsBuilder(current), options);
    }

    /// <summary>
    /// MonoTorrent's default factories, with every socket creator replaced by one that binds to
    /// <see cref="BindAddress"/>, port forwarding and local peer discovery replaced by no-ops, and the disk
    /// writer in a <see cref="FileCreatingPieceWriter"/>, which keeps a file being made from wiping a write to it
    /// and preallocates the file while <see cref="PreallocateFiles"/> is on.
    /// </summary>
    public Factories CreateFactories() {
        var connector = new BoundSocketConnector(BindAddress);

        // HTTP trackers are registered here rather than left to WithHttpClientCreator: MonoTorrent's
        // default "http" and "https" tracker creators call the HTTP client creator of the Factories
        // instance that built them (Factories.Default), not the copy WithHttpClientCreator returns.
        return Factories.Default
            .WithPeerConnectionCreator("ipv4", uri => new SocketPeerConnection(uri, connector))
            .WithPeerConnectionCreator("ipv6", uri => new SocketPeerConnection(uri, connector))
            .WithHttpClientCreator(CreateHttpClient)
            .WithTrackerCreator("http", CreateHttpTracker)
            .WithTrackerCreator("https", CreateHttpTracker)
            .WithTrackerCreator("udp", CreateUdpTracker)
            .WithPieceWriterCreator(maxOpenFiles =>
                new FileCreatingPieceWriter(new DiskWriter(maxOpenFiles), () => PreallocateFiles))
            .WithPortForwarderCreator(() => new NullPortForwarder())
            .WithLocalPeerDiscoveryCreator(() => new NullLocalPeerDiscovery());
    }

    /// <summary>
    /// An HTTP client for a tracker or web seed request on the current handler. MonoTorrent disposes of
    /// the client after each request, so the handler stays with <see cref="HttpHandlers"/>.
    /// </summary>
    internal HttpClient CreateHttpClient(AddressFamily family) {
        var client = new HttpClient(HttpHandlers.For(family), disposeHandler: false) { Timeout = HttpTimeout };
        client.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", _userAgent);
        return client;
    }

    public void Dispose() => HttpHandlers.Dispose();

    private Tracker CreateHttpTracker(Uri uri) => new(
        new HttpTrackerConnection(uri, CreateHttpClient, AddressFamily.InterNetwork),
        new HttpTrackerConnection(uri, CreateHttpClient, AddressFamily.InterNetworkV6));

    private Tracker CreateUdpTracker(Uri uri) => new(
        new BoundUdpTrackerConnection(uri, AddressFamily.InterNetwork, BindAddress),
        new BoundUdpTrackerConnection(uri, AddressFamily.InterNetworkV6, BindAddress));

    /// <summary>
    /// Sets the listener and DHT endpoints from one reading of the bind address, and turns port
    /// forwarding and local peer discovery off. While blocked there are no endpoints at all, so nothing
    /// listens and DHT sends nothing.
    /// </summary>
    private EngineSettings Finish(EngineSettingsBuilder builder, EngineOptions options) {
        var (mode, ipv4, ipv6) = BindAddress.Snapshot();
        var listen = new Dictionary<string, IPEndPoint>();
        IPEndPoint? dht = null;

        switch (mode) {
            case BindMode.Any:
                listen["ipv4"] = new IPEndPoint(IPAddress.Any, options.Port);

                if (Socket.OSSupportsIPv6) {
                    listen["ipv6"] = new IPEndPoint(IPAddress.IPv6Any, options.Port);
                }

                dht = new IPEndPoint(IPAddress.Any, options.Port);
                break;
            case BindMode.Bound:
                listen["ipv4"] = new IPEndPoint(ipv4!, options.Port);

                if (ipv6 is not null) {
                    listen["ipv6"] = new IPEndPoint(ipv6, options.Port);
                }

                dht = new IPEndPoint(ipv4!, options.Port);
                break;
            case BindMode.Blocked:
                break;
        }

        builder.ListenEndPoints = listen;
        builder.DhtEndPoint = options.EnableDht ? dht : null;
        builder.AllowPortForwarding = false;
        builder.AllowLocalPeerDiscovery = false;
        return builder.ToSettings();
    }
}
