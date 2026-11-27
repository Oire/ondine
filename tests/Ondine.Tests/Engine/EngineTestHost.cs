using System.Net;
using System.Net.Sockets;
using MonoTorrent;
using MonoTorrent.Client;
using Oire.Ondine.Engine;
using Oire.Ondine.Engine.Binding;

namespace Oire.Ondine.Tests.Engine;

/// <summary>
/// What the tests that drive a real <see cref="TorrentService"/> share: a temporary folder, a bind address on
/// 127.0.0.1, fake free space and a fake clock, and the services they create, disposed at the end along with
/// the folder. DHT is off and the test torrents have no trackers, so nothing leaves the machine.
/// </summary>
/// <remarks>
/// These tests drive the engine, so they run on the runner's thread with their own timeouts, never inside
/// <c>Gui.Run</c>.
/// </remarks>
internal sealed class EngineTestHost: IAsyncDisposable {
    /// <summary>More free space than any test torrent needs.</summary>
    public const long Plenty = 1024L * 1024 * 1024;

    /// <summary>How long a test waits for a torrent to get somewhere.</summary>
    public static readonly TimeSpan WaitTimeout = TimeSpan.FromSeconds(20);

    /// <summary>The engine options of the tests: DHT off, everything else the default.</summary>
    public static readonly EngineOptions TestOptions = new() { EnableDht = false };

    private readonly List<(EngineBuilder Builder, TorrentService Service)> _created = [];
    private int _storageCount;

    public EngineTestHost() {
        Root = Path.Combine(Path.GetTempPath(), "OndineTests", Guid.NewGuid().ToString("N"));
        Sources = Path.Combine(Root, "sources");
        Downloads = Path.Combine(Root, "downloads");
        Directory.CreateDirectory(Sources);
        BindAddress.SetBound(IPAddress.Loopback, null);
    }

    /// <summary>The temporary folder everything goes in.</summary>
    public string Root { get; }

    /// <summary>Where test torrents and their complete data are made.</summary>
    public string Sources { get; }

    /// <summary>An empty download folder.</summary>
    public string Downloads { get; }

    /// <summary>The bind address of every service created here, bound to 127.0.0.1.</summary>
    public BindAddress BindAddress { get; } = BindAddress.CreateFor(killSwitchEnabled: true);

    public FakeFreeSpaceSource FreeSpace { get; } = new(Plenty);

    public FakeTimeProvider Time { get; } = new();

    /// <summary>Every torrent the services reported added, finished and failed, in order.</summary>
    public List<TorrentInfo> Added { get; } = [];

    public List<TorrentInfo> Finished { get; } = [];

    public List<TorrentInfo> Failed { get; } = [];

    /// <summary>A new data folder for a service.</summary>
    public TorrentStorageService CreateStorage() =>
        new(Path.Combine(Root, "data" + Interlocked.Increment(ref _storageCount)));

    /// <summary>
    /// A service on <paramref name="storage"/> (a new data folder when null), whose events are recorded in
    /// <see cref="Added"/>, <see cref="Finished"/> and <see cref="Failed"/>. With <paramref name="start"/>, it has
    /// had its first start, as the kill switch gives it, so added torrents start at once.
    /// </summary>
    /// <remarks>
    /// The first start of a service with no torrents finishes before it returns (nothing in it waits), so it's
    /// safe to wait for here. A service with stored torrents comes from <see cref="RestoreServiceAsync"/>.
    /// </remarks>
    public TorrentService CreateService(
        EngineOptions? options = null,
        TorrentStorageService? storage = null,
        bool start = true
    ) {
        storage ??= CreateStorage();
        var builder = new EngineBuilder(BindAddress, storage.CacheDirectory);
        var service = new TorrentService(builder, options ?? TestOptions, FreeSpace, storage, Time);
        service.TorrentAdded += (_, info) => Record(Added, info);
        service.TorrentFinished += (_, info) => Record(Finished, info);
        service.TorrentFailed += (_, info) => Record(Failed, info);

        lock (_created) {
            _created.Add((builder, service));
        }

        if (start) {
            service.StartAsync().GetAwaiter().GetResult();
        }

        return service;
    }

    /// <summary>
    /// A service on <paramref name="storage"/> that restored the torrents kept there and then had its first
    /// start, as Ondine does at startup with the kill switch off or protected.
    /// </summary>
    public async Task<TorrentService> RestoreServiceAsync(TorrentStorageService storage, EngineOptions? options = null) {
        var service = CreateService(options, storage, start: false);
        await service.RestoreAsync();
        await service.StartAsync();
        return service;
    }

    /// <summary>The builder <paramref name="service"/>'s engine was built with.</summary>
    public EngineBuilder BuilderOf(TorrentService service) {
        lock (_created) {
            return _created.Single(pair => pair.Service == service).Builder;
        }
    }

    /// <summary>Ends a service before the test does, as quitting Ondine would.</summary>
    public async Task ShutDownAsync(TorrentService service) {
        (EngineBuilder Builder, TorrentService Service) created;

        lock (_created) {
            created = _created.Single(pair => pair.Service == service);
            _created.Remove(created);
        }

        await service.DisposeAsync();
        created.Builder.Dispose();
    }

    /// <summary>Waits until the torrent's snapshot meets <paramref name="condition"/>.</summary>
    /// <exception cref="TimeoutException">It didn't within <see cref="WaitTimeout"/>.</exception>
    public static async Task<TorrentInfo> WaitForAsync(
        TorrentService service,
        string id,
        Func<TorrentInfo, bool> condition,
        TimeSpan? timeout = null
    ) {
        var limit = timeout ?? WaitTimeout;
        using var cancellation = new CancellationTokenSource(limit);
        TorrentInfo? last = null;

        try {
            while (true) {
                last = service.GetInfo(id);

                if (last is not null && condition(last)) {
                    return last;
                }

                await Task.Delay(50, cancellation.Token);
            }
        } catch (OperationCanceledException) {
            throw new TimeoutException($"Torrent {id} didn't get there in {limit}; last seen: {last}");
        }
    }

    /// <summary>
    /// Opens a torrent's fast-resume file without letting anyone write it, as MonoTorrent's own write of it does
    /// while it lasts, so a stop's write of it fails until this is disposed of.
    /// </summary>
    /// <remarks>
    /// MonoTorrent may still be writing the file, without waiting, from the torrent's start; it's opened once
    /// that write is done.
    /// </remarks>
    /// <exception cref="TimeoutException">It couldn't be opened within <see cref="WaitTimeout"/>.</exception>
    public static async Task<FileStream> HoldFastResumeFileAsync(TorrentService service, string id) {
        var path = service.EngineSettings.GetFastResumePath(service.EntryOf(id)!.Manager.InfoHashes);
        using var cancellation = new CancellationTokenSource(WaitTimeout);

        try {
            while (true) {
                try {
                    return new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
                } catch (IOException) {
                    await Task.Delay(10, cancellation.Token);
                }
            }
        } catch (OperationCanceledException) {
            throw new TimeoutException($"The fast-resume file {path} stayed in use for {WaitTimeout}");
        }
    }

    /// <summary>
    /// A stop for <see cref="TorrentService.StopManager"/> that meets MonoTorrent's two stop races at once, the
    /// first time: the torrent stops, then runs again, as a start that finishes after the stop runs it, and the
    /// stop fails with the <see cref="IOException"/> of its fast-resume write meeting the start's. Every later
    /// stop is a real one. <paramref name="stopping"/> is called before each stop.
    /// </summary>
    /// <remarks>
    /// A torrent that has just started may still be writing its fast-resume file; wait for that write with
    /// <see cref="WaitForFastResumeWriteAsync"/> first, or the start made here can fail on the file.
    /// </remarks>
    public static Func<TorrentManager, TimeSpan, Task> StopUndoneOnce(Action<TorrentManager> stopping) {
        var undone = 0;

        return async (manager, timeout) => {
            stopping(manager);

            if (Interlocked.Exchange(ref undone, 1) != 0) {
                await manager.StopAsync(timeout);
                return;
            }

            try {
                await manager.StopAsync(timeout);
            } catch (IOException) when (manager.State == TorrentState.Stopped) {
                // MonoTorrent's own write of the file, from the torrent's start, met this one; it stopped all the same.
            }

            await manager.StartAsync();
            await WaitForStateAsync(manager, state => state is TorrentState.Downloading or TorrentState.Seeding);
            throw new IOException("The fast-resume file is being written by the torrent's start");
        };
    }

    /// <summary>Waits until a torrent's MonoTorrent state meets <paramref name="condition"/>.</summary>
    /// <exception cref="TimeoutException">It didn't within <see cref="WaitTimeout"/>.</exception>
    public static async Task WaitForStateAsync(TorrentManager manager, Func<TorrentState, bool> condition) {
        using var cancellation = new CancellationTokenSource(WaitTimeout);

        try {
            while (!condition(manager.State)) {
                await Task.Delay(10, cancellation.Token);
            }
        } catch (OperationCanceledException) {
            throw new TimeoutException($"Torrent {manager.Name} stayed {manager.State} for {WaitTimeout}");
        }
    }

    /// <summary>Waits until MonoTorrent's write of a torrent's fast-resume file, from its start, is done.</summary>
    /// <exception cref="TimeoutException">The file stayed in use for <see cref="WaitTimeout"/>.</exception>
    public static async Task WaitForFastResumeWriteAsync(TorrentService service, string id) {
        var held = await HoldFastResumeFileAsync(service, id);
        await held.DisposeAsync();
    }

    /// <summary>A TCP port on 127.0.0.1 that's free right now.</summary>
    public static int FreePort() {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        return ((IPEndPoint)listener.LocalEndpoint).Port;
    }

    public async ValueTask DisposeAsync() {
        (EngineBuilder Builder, TorrentService Service)[] created;

        lock (_created) {
            created = [.. _created];
            _created.Clear();
        }

        foreach (var (builder, service) in created) {
            await service.DisposeAsync();
            builder.Dispose();
        }

        DeleteRoot();
    }

    private static void Record(List<TorrentInfo> list, TorrentInfo info) {
        lock (list) {
            list.Add(info);
        }
    }

    private void DeleteRoot() {
        for (var attempt = 0; attempt < 5 && Directory.Exists(Root); attempt++) {
            try {
                Directory.Delete(Root, recursive: true);
            } catch (IOException) {
                Thread.Sleep(200);
            } catch (UnauthorizedAccessException) {
                Thread.Sleep(200);
            }
        }
    }
}
