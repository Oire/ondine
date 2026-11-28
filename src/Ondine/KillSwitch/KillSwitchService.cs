using System.Net;
using Oire.Ondine.Engine;
using Serilog;
using static Oire.Ondine.Engine.EngineText;

namespace Oire.Ondine.KillSwitch;

/// <summary>
/// The kill switch: watches the chosen VPN adapter and keeps the engine on its addresses, stopping it the
/// moment they go or change, and never starting it without them.
/// </summary>
/// <remarks>
/// <para>
/// Every check (<see cref="EvaluateAsync"/>) runs on an adapter change, on a two-second timer and on
/// <see cref="ConfigureAsync"/>, never two at once, and follows the "Kill switch flow" of the plan: stop first,
/// then bind, then start or resume.
/// </para>
/// <para>
/// Torrents a block stopped resume by themselves only with automatic resume on. When the user asked for the
/// block, by turning the switch on or choosing another adapter, they resume once protection is reached, whatever
/// that setting says. A changed address while protected is a block like any other.
/// </para>
/// </remarks>
internal sealed class KillSwitchService: IKillSwitchState, IKillSwitchControl, IAsyncDisposable {
    /// <summary>How often the adapter is checked without a change event.</summary>
    internal static readonly TimeSpan CheckInterval = TimeSpan.FromSeconds(2);

    private static readonly ILogger Logger = Log.ForContext<KillSwitchService>();

    private readonly INetworkSource _network;
    private readonly IEngineControl _engine;
    private readonly TimeProvider _time;
    private readonly TimeSpan _interval;
    private readonly SemaphoreSlim _evaluating = new(1, 1);
    private readonly Lock _stateLock = new();
    private volatile KillSwitchOptions _options;
    private KillSwitchState _state;
    private string? _reason;
    private ITimer? _timer;
    private bool _disposed;

    // Only read and written inside an evaluation.
    private bool _engineStarted;
    private bool _enabledBefore;
    private (string? Name, string? Id) _adapterBefore;
    private (IPAddress IPv4, IPAddress? IPv6)? _bound;
    private bool _userAskedForBlock;

    // Whether the engine is stopped for a block, with nothing running and nothing bound: true from a stop for a
    // block until a rebind succeeds. A block stops the engine unless this says it's stopped already, whatever the
    // state says: a start that failed after a rebind leaves the state Blocked with the engine bound.
    private bool _stoppedForBlock;

    /// <param name="network">Where the adapters are read from.</param>
    /// <param name="engine">The engine to start, stop, rebind and resume.</param>
    /// <param name="options">The kill switch settings at startup.</param>
    /// <param name="time">The clock of the timer; the system's when null.</param>
    /// <param name="interval">
    /// How often to check without a change event; <see cref="CheckInterval"/> when null, never with
    /// <see cref="Timeout.InfiniteTimeSpan"/>.
    /// </param>
    public KillSwitchService(
        INetworkSource network,
        IEngineControl engine,
        KillSwitchOptions options,
        TimeProvider? time = null,
        TimeSpan? interval = null
    ) {
        _network = network ?? throw new ArgumentNullException(nameof(network));
        _engine = engine ?? throw new ArgumentNullException(nameof(engine));
        _options = options ?? throw new ArgumentNullException(nameof(options));
        _time = time ?? TimeProvider.System;
        _interval = interval ?? CheckInterval;

        // With the switch on, it starts blocked, as the engine's bind address does, until a check finds the adapter.
        _enabledBefore = options.Enabled;
        _adapterBefore = (options.AdapterName, options.AdapterId);
        _stoppedForBlock = options.Enabled;
        _state = options.Enabled ? KillSwitchState.Blocked : KillSwitchState.Off;
        _reason = options.Enabled ? NotConnected(options, null) : null;
    }

    public event EventHandler? StateChanged;

    public KillSwitchState State {
        get {
            lock (_stateLock) {
                return _state;
            }
        }
    }

    public string? Reason {
        get {
            lock (_stateLock) {
                return _reason;
            }
        }
    }

    /// <summary>The options in force.</summary>
    internal KillSwitchOptions Options => _options;

    /// <summary>Starts watching: change events, the timer, and the first check, which this waits for.</summary>
    public async Task StartWatchingAsync() {
        _network.Changed += OnNetworkChanged;

        if (_interval != Timeout.InfiniteTimeSpan) {
            _timer = _time.CreateTimer(OnTimer, null, _interval, _interval);
        }

        await EvaluateAsync().ConfigureAwait(false);
    }

    /// <summary>Puts new kill switch settings in force and checks at once.</summary>
    public Task ConfigureAsync(KillSwitchOptions options) {
        _options = options ?? throw new ArgumentNullException(nameof(options));
        Logger.Information(
            "Kill switch settings: enabled {Enabled}, adapter {Name} ({Id}), automatic resume {AutoResume}",
            options.Enabled, options.AdapterName, options.AdapterId, options.AutoResume
        );
        return EvaluateAsync();
    }

    /// <summary>Checks the adapter and acts on what changed; one check at a time.</summary>
    public async Task EvaluateAsync() {
        await _evaluating.WaitAsync().ConfigureAwait(false);

        try {
            if (_disposed) {
                return;
            }

            var options = _options;

            try {
                await EvaluateLockedAsync(options).ConfigureAwait(false);
            } catch (Exception ex) when (ex is not OutOfMemoryException) {
                Logger.Error(ex, "The kill switch check failed");

                // The details are in the log; the user gets a plain sentence.
                if (options.Enabled) {
                    await BlockLockedAsync(_("VPN protection couldn't check the adapter")).ConfigureAwait(false);
                }
            }
        } finally {
            _evaluating.Release();
        }
    }

    public async ValueTask DisposeAsync() {
        _network.Changed -= OnNetworkChanged;

        if (_timer is not null) {
            await _timer.DisposeAsync().ConfigureAwait(false);
        }

        await _evaluating.WaitAsync().ConfigureAwait(false);

        try {
            _disposed = true;
        } finally {
            _evaluating.Release();
        }
    }

    private async Task EvaluateLockedAsync(KillSwitchOptions options) {
        if (!options.Enabled) {
            await EvaluateOffLockedAsync().ConfigureAwait(false);
            return;
        }

        var adapterChoice = (options.AdapterName, options.AdapterId);

        if (!_enabledBefore) {
            // Off → on: whatever was bound to any address goes, and the user asked for it.
            Logger.Information("The kill switch was turned on");
            _enabledBefore = true;
            _userAskedForBlock = true;
            _bound = null;
        } else if (adapterChoice != _adapterBefore) {
            Logger.Information("The kill switch adapter changed to {Name} ({Id})", options.AdapterName, options.AdapterId);
            _userAskedForBlock = true;
        }

        _adapterBefore = adapterChoice;
        var adapter = AdapterMatcher.Find(_network.GetAdapters(), options.AdapterName, options.AdapterId);

        if (adapter is not { IsUp: true, IPv4: { } ipv4 }) {
            await BlockLockedAsync(NotConnected(options, adapter)).ConfigureAwait(false);
            return;
        }

        var ipv6 = adapter.IPv6;

        if (State == KillSwitchState.Protected && _bound is { } bound
            && bound.IPv4.Equals(ipv4) && Equals(bound.IPv6, ipv6)) {
            // Nothing was stopped, so there's nothing for a request of the user's to resume later.
            _userAskedForBlock = false;
            return;
        }

        // 1. Stop first, unless nothing runs or is bound.
        await StopForBlockLockedAsync().ConfigureAwait(false);

        // A changed address while protected is a block like any other, and the user hears of it: VPN lost now,
        // VPN back once the new address is bound. Another adapter chosen in Settings isn't a loss: it stays
        // Protected through the rebind, so no alarm sounds for the user's own choice.
        if (State == KillSwitchState.Protected && !_userAskedForBlock) {
            SetState(KillSwitchState.Blocked, _("{0}'s address changed", adapter.Name));
        }

        _bound = null;

        // 2. Bind.
        try {
            await _engine.RebindAsync(ipv4, ipv6).ConfigureAwait(false);
        } catch (Exception ex) when (ex is not OutOfMemoryException) {
            // The details are in the log; the user gets a plain sentence.
            Logger.Warning(ex, "Binding to {Adapter} failed", adapter.Name);
            SetState(KillSwitchState.Blocked, _("Can't use {0}", adapter.Name));
            return;
        }

        _bound = (ipv4, ipv6);
        _stoppedForBlock = false;

        // 3. and 4. Start, or resume what a block stopped.
        if (!_engineStarted) {
            await _engine.StartAsync().ConfigureAwait(false);
            _engineStarted = true;
            _userAskedForBlock = false;
        } else if (_userAskedForBlock || options.AutoResume) {
            await _engine.ResumeAfterBlockAsync().ConfigureAwait(false);
            _userAskedForBlock = false;
        }

        // 5.
        SetState(KillSwitchState.Protected, null);
    }

    private async Task EvaluateOffLockedAsync() {
        if (_enabledBefore) {
            Logger.Information("The kill switch was turned off");

            try {
                await _engine.RebindAsync(null, null).ConfigureAwait(false);
            } catch (Exception ex) when (ex is not OutOfMemoryException) {
                // It stays blocked and the next check tries again.
                // The details are in the log; the user gets a plain sentence.
                Logger.Warning(ex, "Unbinding the engine failed");
                SetState(KillSwitchState.Blocked, _("VPN protection couldn't be turned off"));
                return;
            }

            _stoppedForBlock = false;
            _enabledBefore = false;
            _userAskedForBlock = false;
            _bound = null;

            if (_engineStarted) {
                await _engine.ResumeAfterBlockAsync().ConfigureAwait(false);
            }
        }

        if (!_engineStarted) {
            await _engine.StartAsync().ConfigureAwait(false);
            _engineStarted = true;
        }

        SetState(KillSwitchState.Off, null);
    }

    /// <summary>
    /// Blocks: stops the engine unless it's stopped for a block already (nothing runs or is bound then), and
    /// records why.
    /// </summary>
    private async Task BlockLockedAsync(string reason) {
        try {
            await StopForBlockLockedAsync().ConfigureAwait(false);
        } catch (Exception ex) when (ex is not OutOfMemoryException) {
            // StopForBlockAsync blocks every socket before anything that can fail; the next check stops again.
            Logger.Error(ex, "Stopping the engine for a block failed");
        }

        _bound = null;
        SetState(KillSwitchState.Blocked, reason);
    }

    /// <summary>Stops the engine for a block, unless it's stopped for one already.</summary>
    private async Task StopForBlockLockedAsync() {
        if (_stoppedForBlock) {
            return;
        }

        await _engine.StopForBlockAsync().ConfigureAwait(false);
        _stoppedForBlock = true;
    }

    private void SetState(KillSwitchState state, string? reason) {
        lock (_stateLock) {
            if (_state == state && _reason == reason) {
                return;
            }

            _state = state;
            _reason = reason;
        }

        Logger.Information("Kill switch: {State} {Reason}", state, reason);
        StateChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Why the switch blocks when the adapter isn't usable, in plain words.</summary>
    private static string NotConnected(KillSwitchOptions options, AdapterInfo? adapter) {
        var name = adapter?.Name ?? options.AdapterName;

        return String.IsNullOrEmpty(name) && String.IsNullOrEmpty(options.AdapterId)
            ? _("No VPN adapter is chosen")
            : _("{0} is not connected", String.IsNullOrEmpty(name) ? _("The VPN adapter") : name);
    }

    // An event handler, so async void; nothing may escape it, or the process ends.
    private async void OnNetworkChanged(object? sender, EventArgs e) => await EvaluateSafelyAsync().ConfigureAwait(false);

    // The timer's callback, so async void; nothing may escape it, or the process ends.
    private async void OnTimer(object? state) => await EvaluateSafelyAsync().ConfigureAwait(false);

    private async Task EvaluateSafelyAsync() {
        try {
            await EvaluateAsync().ConfigureAwait(false);
        } catch (ObjectDisposedException) {
            // Ondine is closing.
        } catch (Exception ex) {
            Logger.Error(ex, "The kill switch check failed");
        }
    }
}
