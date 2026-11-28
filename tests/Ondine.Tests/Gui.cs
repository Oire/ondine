using WxKit;

namespace Oire.Ondine.Tests;

/// <summary>
/// Runs test code on the GUI thread, and keeps the application alive between tests. Adapted from
/// wxKit's own test project (https://github.com/trypsynth/wxkit, <c>tests/WxKit.Tests/Gui.cs</c>).
/// </summary>
/// <remarks>
/// Only GUI code belongs in a <see cref="Run(Action)"/> body. Tests that need the network or the
/// engine run on the runner's thread with their own timeout, because a body that takes longer
/// than <see cref="Timeout"/> fails.
/// </remarks>
internal static class Gui {
    private static readonly List<Exception> Unhandled = [];
    private static readonly List<AssertFailedEventArgs> Assertions = [];
    private static Frame? _keeper;

    /// <summary>How long a GUI body may take before the test fails.</summary>
    public static TimeSpan Timeout { get; } = TimeSpan.FromSeconds(10);

    /// <summary>
    /// Called once, on the GUI thread, before the runner starts. The event loop ends when the last
    /// top-level window goes, so a hidden frame outlives every test.
    /// </summary>
    public static void Start() {
        _keeper = new Frame(null, "Ondine tests");
        Application.UnhandledException += (_, e) => {
            lock (Unhandled) {
                Unhandled.Add(e.Exception);
            }

            e.Handled = true;
        };
        Application.AssertFailed += (_, e) => {
            lock (Assertions) {
                Assertions.Add(e);
            }

            e.Handled = true;
        };
    }

    /// <summary>
    /// Ends the event loop once the runner is done. Exiting directly, rather than waiting for the
    /// last window to go, means a test that leaks a window cannot keep the run from ending.
    /// </summary>
    public static void Stop() => Application.Post(() => {
        _keeper?.Destroy();
        Application.Exit();
    });

    /// <summary>Runs <paramref name="body"/> on the GUI thread.</summary>
    public static Task Run(Action body) => Run(() => {
        body();
        return Task.CompletedTask;
    });

    /// <summary>Runs <paramref name="body"/> on the GUI thread and returns its result.</summary>
    public static Task<T> Run<T>(Func<T> body) => Run(() => Task.FromResult(body()));

    /// <summary>Runs <paramref name="body"/> on the GUI thread, continuations included.</summary>
    public static Task Run(Func<Task> body) => Run(async () => {
        await body();
        return true;
    });

    /// <summary>
    /// Runs <paramref name="body"/> on the GUI thread, continuations included, and returns its
    /// result. An exception that escapes an event handler while it runs fails the test, since
    /// nothing else would see it, and so does a failed wxWidgets assertion, which means the test,
    /// or Ondine, called wxWidgets wrongly.
    /// </summary>
    public static Task<T> Run<T>(Func<Task<T>> body) {
        TaskCompletionSource<T> completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
        Application.Post(async () => {
            TakeUnhandled();
            TakeAssertions();
            try {
                var result = await body().WaitAsync(Timeout);
                var unhandled = TakeUnhandled();
                if (unhandled.Length > 0) {
                    throw new AggregateException("An event handler threw.", unhandled);
                }

                var assertions = TakeAssertions();
                if (assertions.Length > 0) {
                    throw new InvalidOperationException(
                        String.Join("\n", assertions.Select(assertion => assertion.ToString()))
                    );
                }

                completion.SetResult(result);
            } catch (Exception error) {
                completion.SetException(error);
            }
        });
        return completion.Task;
    }

    /// <summary>
    /// Runs <paramref name="body"/> with a new frame, which is destroyed afterwards if the body
    /// did not destroy it.
    /// </summary>
    public static Task WithFrame(Func<Frame, Task> body) => Run(async () => {
        Frame frame = new(null, "Test frame");
        try {
            await body(frame);
        } finally {
            if (!frame.IsDestroyed) {
                frame.Destroy();
            }
        }
    });

    /// <inheritdoc cref="WithFrame(Func{Frame, Task})"/>
    public static Task WithFrame(Action<Frame> body) => WithFrame(frame => {
        body(frame);
        return Task.CompletedTask;
    });

    /// <summary>
    /// Lets the event loop run until <paramref name="condition"/> holds, such as until a window
    /// wxWidgets destroys at idle time is gone.
    /// </summary>
    public static async Task WaitUntil(Func<bool> condition) {
        var deadline = DateTime.UtcNow + Timeout;
        while (!condition()) {
            if (DateTime.UtcNow > deadline) {
                throw new TimeoutException("The condition did not hold in time.");
            }

            await Task.Delay(10);
        }
    }

    /// <summary>
    /// Ends <paramref name="dialog"/>'s modal loop with <paramref name="id"/> if it's still running after three
    /// seconds: a test whose own action should have closed the dialog then fails on the id, instead of leaving a
    /// modal loop running under the tests that follow.
    /// </summary>
    public static void EndModalLater(Dialog dialog, int id) =>
        _ = Task.Delay(TimeSpan.FromSeconds(3)).ContinueWith(_ => Application.Post(() => {
            if (!dialog.IsDestroyed && dialog.IsModal) {
                dialog.EndModal(id);
            }
        }), TaskScheduler.Default);

    /// <summary>The exceptions that escaped event handlers since the last call.</summary>
    public static Exception[] TakeUnhandled() {
        lock (Unhandled) {
            Exception[] taken = [.. Unhandled];
            Unhandled.Clear();
            return taken;
        }
    }

    /// <summary>The wxWidgets assertions that failed since the last call, for a test that expects one.</summary>
    public static AssertFailedEventArgs[] TakeAssertions() {
        lock (Assertions) {
            AssertFailedEventArgs[] taken = [.. Assertions];
            Assertions.Clear();
            return taken;
        }
    }
}
