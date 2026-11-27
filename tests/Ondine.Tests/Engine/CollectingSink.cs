using Serilog;
using Serilog.Core;
using Serilog.Events;

namespace Oire.Ondine.Tests.Engine;

/// <summary>A Serilog sink that keeps what's logged, so a test can check that a problem was logged.</summary>
internal sealed class CollectingSink: ILogEventSink {
    private readonly Lock _lock = new();
    private readonly List<LogEvent> _events = [];

    /// <summary>What was logged, in order.</summary>
    public IReadOnlyList<LogEvent> Events {
        get {
            lock (_lock) {
                return [.. _events];
            }
        }
    }

    /// <summary>A logger that writes everything to a new sink.</summary>
    public static (ILogger Logger, CollectingSink Sink) CreateLogger() {
        var sink = new CollectingSink();
        var logger = new LoggerConfiguration().MinimumLevel.Verbose().WriteTo.Sink(sink).CreateLogger();
        return (logger, sink);
    }

    public void Emit(LogEvent logEvent) {
        lock (_lock) {
            _events.Add(logEvent);
        }
    }
}
