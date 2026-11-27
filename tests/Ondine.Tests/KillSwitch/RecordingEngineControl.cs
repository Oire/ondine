using System.Net;
using Oire.Ondine.Engine;
using Oire.Ondine.Engine.Binding;

namespace Oire.Ondine.Tests.KillSwitch;

/// <summary>
/// An engine that writes down what the kill switch asks of it, in order, and moves a real
/// <see cref="BindAddress"/> as <c>TorrentService</c> does: blocked on a stop for a block, bound or any on a
/// rebind, and blocked again when a rebind fails.
/// </summary>
internal sealed class RecordingEngineControl: IEngineControl {
    private readonly Lock _lock = new();
    private readonly List<(string Call, BindMode Mode)> _calls = [];

    public RecordingEngineControl(bool killSwitchEnabled) => BindAddress = BindAddress.CreateFor(killSwitchEnabled);

    public BindAddress BindAddress { get; }

    /// <summary>Thrown by every rebind while set.</summary>
    public Exception? RebindFailure { get; set; }

    /// <summary>How long a stop for a block takes, so checks can overlap it.</summary>
    public TimeSpan StopDelay { get; set; }

    /// <summary>
    /// Every call, in order: "Start", "StopForBlock", "Rebind 10.64.0.2 none", "Rebind 10.64.0.2 fd00::2",
    /// "Rebind any", "ResumeAfterBlock".
    /// </summary>
    public IReadOnlyList<string> Calls {
        get {
            lock (_lock) {
                return [.. _calls.Select(call => call.Call)];
            }
        }
    }

    /// <summary>The bind mode as each call came in, in the order of <see cref="Calls"/>.</summary>
    public IReadOnlyList<BindMode> ModesAtCall {
        get {
            lock (_lock) {
                return [.. _calls.Select(call => call.Mode)];
            }
        }
    }

    /// <summary>Forgets the calls so far.</summary>
    public void Clear() {
        lock (_lock) {
            _calls.Clear();
        }
    }

    public Task StartAsync() {
        Record("Start");
        return Task.CompletedTask;
    }

    public async Task StopForBlockAsync() {
        Record("StopForBlock");
        BindAddress.SetBlocked();

        if (StopDelay > TimeSpan.Zero) {
            await Task.Delay(StopDelay);
        }
    }

    public Task RebindAsync(IPAddress? ipv4, IPAddress? ipv6) {
        Record(ipv4 is null ? "Rebind any" : $"Rebind {ipv4} {ipv6?.ToString() ?? "none"}");

        try {
            if (RebindFailure is { } failure) {
                throw failure;
            }

            if (ipv4 is null) {
                BindAddress.SetAny();
            } else {
                BindAddress.SetBound(ipv4, ipv6);
            }
        } catch {
            BindAddress.SetBlocked();
            throw;
        }

        return Task.CompletedTask;
    }

    public Task ResumeAfterBlockAsync() {
        Record("ResumeAfterBlock");
        return Task.CompletedTask;
    }

    private void Record(string call) {
        lock (_lock) {
            _calls.Add((call, BindAddress.Mode));
        }
    }
}
