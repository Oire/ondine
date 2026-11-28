using Oire.Ondine.Engine;
using Serilog;
using Windows.Networking.Connectivity;

namespace Oire.Ondine.Services;

/// <summary>
/// Pauses on metered networks: watches whether Windows reports the connection as metered and, with "Pause on
/// metered networks" on, holds the torrents while it is and lets them go when it isn't.
/// </summary>
/// <remarks>
/// <para>
/// A network is metered when its cost type is Fixed or Variable, when it's roaming, or when it's over its data
/// limit. Only connected networks that reach the internet count, and VPN connections don't: their cost says
/// nothing about the link underneath. The connection is metered when any network that counts is.
/// </para>
/// <para>
/// The torrents are held when the connection turns metered, not on every check while it stays metered, so a
/// torrent the user resumes by hand on a metered network runs on until the network turns unmetered and metered
/// again. The first check holds or releases them in any case, so the holds of the last session don't linger.
/// </para>
/// <para>
/// Every check (<see cref="EvaluateAsync"/>) runs on a change event and on <see cref="ConfigureAsync"/>, never two
/// at once.
/// </para>
/// </remarks>
internal sealed class MeteredNetworkService: IMeteredState, IMeteredWatch, IAsyncDisposable {
    private static readonly ILogger Logger = Log.ForContext<MeteredNetworkService>();

    private readonly IConnectionCostSource _source;
    private readonly IMeteredControl _torrents;
    private readonly SemaphoreSlim _evaluating = new(1, 1);
    private volatile bool _isMetered;
    private volatile bool _pauseOnMetered;
    private bool _checked;
    private bool _disposed;

    /// <param name="source">Where the networks' costs are read from.</param>
    /// <param name="torrents">The torrents to hold and release.</param>
    /// <param name="pauseOnMetered">Whether "Pause on metered networks" is on at startup.</param>
    public MeteredNetworkService(IConnectionCostSource source, IMeteredControl torrents, bool pauseOnMetered) {
        _source = source ?? throw new ArgumentNullException(nameof(source));
        _torrents = torrents ?? throw new ArgumentNullException(nameof(torrents));
        _pauseOnMetered = pauseOnMetered;
    }

    public event EventHandler? Changed;

    public bool IsMetered => _isMetered;

    /// <summary>Whether torrents pause while the connection is metered.</summary>
    internal bool PausesOnMetered => _pauseOnMetered;

    /// <summary>Starts watching: change events, and the first check, which this waits for.</summary>
    public async Task StartAsync() {
        _source.Changed += OnSourceChanged;
        await EvaluateAsync().ConfigureAwait(false);
    }

    /// <summary>
    /// Turns "Pause on metered networks" on or off. Turned on while the connection is metered, it holds the
    /// torrents at once; turned off, it releases every torrent it held.
    /// </summary>
    public async Task ConfigureAsync(bool pauseOnMetered) {
        await _evaluating.WaitAsync().ConfigureAwait(false);

        try {
            if (_disposed || _pauseOnMetered == pauseOnMetered) {
                return;
            }

            _pauseOnMetered = pauseOnMetered;
            Logger.Information("Pause on metered networks: {On}", pauseOnMetered);

            if (!_checked) {
                // The first check decides.
                return;
            }

            if (!pauseOnMetered) {
                await _torrents.ReleaseMeteredAsync().ConfigureAwait(false);
            } else if (_isMetered) {
                await _torrents.HoldForMeteredAsync().ConfigureAwait(false);
            }
        } finally {
            _evaluating.Release();
        }
    }

    /// <summary>Reads the networks' costs and acts on a change; one check at a time.</summary>
    public async Task EvaluateAsync() {
        bool changed;
        await _evaluating.WaitAsync().ConfigureAwait(false);

        try {
            if (_disposed) {
                return;
            }

            bool metered;

            try {
                metered = IsMeteredNetwork(_source.GetConnections());
            } catch (Exception ex) when (ex is not OutOfMemoryException) {
                // Nothing is known, so nothing changes.
                Logger.Warning(ex, "The network costs couldn't be read");
                return;
            }

            var first = !_checked;
            changed = metered != _isMetered;

            if (changed || first) {
                Logger.Information("Metered connection: {Metered}", metered);

                try {
                    if (metered && _pauseOnMetered) {
                        await _torrents.HoldForMeteredAsync().ConfigureAwait(false);
                    } else if (!metered || first) {
                        await _torrents.ReleaseMeteredAsync().ConfigureAwait(false);
                    }
                } catch (Exception ex) when (ex is not OutOfMemoryException) {
                    // The change isn't recorded, so the next event or check tries again, and tells of it then.
                    Logger.Error(ex, "The torrents couldn't be held or released for the metered connection");
                    return;
                }
            }

            // Recorded once the torrents follow it.
            _isMetered = metered;
            _checked = true;
        } finally {
            _evaluating.Release();
        }

        if (changed) {
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    public async ValueTask DisposeAsync() {
        _source.Changed -= OnSourceChanged;
        await _evaluating.WaitAsync().ConfigureAwait(false);

        try {
            _disposed = true;
        } finally {
            _evaluating.Release();
        }
    }

    /// <summary>
    /// Whether any of <paramref name="connections"/> that counts is metered: connected to the internet, not a
    /// VPN, and Fixed, Variable, roaming or over its data limit.
    /// </summary>
    internal static bool IsMeteredNetwork(IEnumerable<ConnectionCost> connections) {
        ArgumentNullException.ThrowIfNull(connections);

        return connections.Any(connection => connection.HasInternetAccess && !connection.IsVpn
            && (connection.CostType is NetworkCostType.Fixed or NetworkCostType.Variable
                || connection.IsRoaming || connection.IsOverDataLimit));
    }

    // An event handler, so async void; nothing may escape it, or the process ends.
    private async void OnSourceChanged(object? sender, EventArgs e) {
        try {
            await EvaluateAsync().ConfigureAwait(false);
        } catch (ObjectDisposedException) {
            // Ondine is closing.
        } catch (Exception ex) {
            Logger.Error(ex, "The metered network check failed");
        }
    }
}
