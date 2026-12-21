using Serilog;
using WxKit;

namespace Oire.Ondine.Services;

/// <summary>
/// Keeps Ondine to one running copy, over wxKit's <see cref="SingleInstance"/>. A copy started later, by opening
/// a <c>.torrent</c> file or a magnet link from another program, hands its arguments to the first and exits;
/// the first raises <see cref="ArgumentsReceived"/> with what it should add and <see cref="ActivationRequested"/>
/// to come to the front.
/// </summary>
/// <remarks>
/// <see cref="Claim"/> runs at the very start of <c>Main</c>, before the settings or the torrents are touched.
/// <see cref="Listen"/> runs in <see cref="Application.Run(Action)"/>'s start-up action, once the handlers are
/// added; what arrives before then waits for it. Both events are raised on the GUI thread.
/// </remarks>
internal sealed class SingleInstanceService: IDisposable {
    private readonly SingleInstance _instance;
    private bool _listening;
    private bool _disposed;

    private SingleInstanceService(SingleInstance instance, ParsedInput initialInput) {
        _instance = instance;
        InitialInput = initialInput;
    }

    /// <summary>
    /// The copy of Ondine that runs is asked to come to the front: a later copy was started with something to
    /// add, or with nothing at all. A copy started only with <c>--minimized</c>, as the Run entry starts it, asks
    /// for nothing.
    /// </summary>
    public event EventHandler? ActivationRequested;

    /// <summary>A later copy was started with arguments: the torrents to add and how many items were ignored.</summary>
    public event EventHandler<ArgumentsReceivedEventArgs>? ArgumentsReceived;

    /// <summary>What this copy was started with, read once when it claimed its place.</summary>
    public ParsedInput InitialInput { get; }

    /// <summary>
    /// The torrents this copy was started with, as when Ondine wasn't running and a <c>.torrent</c> file was
    /// opened. They're added once the window is shown and the kill switch has made its first check.
    /// </summary>
    public IReadOnlyList<AddRequest> InitialRequests => InitialInput.Requests;

    /// <summary>Whether this copy was started with <c>--minimized</c>.</summary>
    public bool StartMinimized => InitialInput.StartMinimized;

    /// <summary>
    /// Becomes the one running copy, or hands <paramref name="arguments"/> to the copy that already runs.
    /// </summary>
    /// <param name="name">The name copies know each other by, <c>App.AppUserModelId</c> outside tests.</param>
    /// <param name="arguments">This copy's command-line arguments, without the program's path.</param>
    /// <param name="currentFolder">The folder relative paths in <paramref name="arguments"/> are resolved against.</param>
    /// <returns>The service when this copy is the first, or null when another copy took the arguments.</returns>
    /// <exception cref="IOException">Another copy runs but didn't answer.</exception>
    public static SingleInstanceService? Claim(string name, IReadOnlyList<string> arguments, string currentFolder) {
        ArgumentNullException.ThrowIfNull(arguments);

        // The first copy may run in another folder, so it gets full paths.
        var forwarded = InputParser.WithFullPaths(arguments, currentFolder);
        var instance = SingleInstance.Claim(name, forwarded);
        if (instance is null) {
            return null;
        }

        try {
            return new SingleInstanceService(instance, InputParser.ParseArguments(forwarded, currentFolder));
        } catch {
            instance.Dispose();
            throw;
        }
    }

    /// <summary>
    /// Starts raising the events for copies started later, including those that came before this call. Call it on
    /// the GUI thread, once the handlers are added.
    /// </summary>
    public void Listen() {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_listening) {
            return;
        }

        _listening = true;
        _instance.MessageReceived += OnMessageReceived;
    }

    public void Dispose() {
        if (_disposed) {
            return;
        }

        _disposed = true;
        if (_listening) {
            _instance.MessageReceived -= OnMessageReceived;
        }

        _instance.Dispose();
    }

    private void OnMessageReceived(object? sender, SingleInstanceMessageEventArgs e) {
        // The later copy made its paths full, so the folder here only matters for one that didn't.
        var input = InputParser.ParseArguments(e.Arguments, Environment.CurrentDirectory);
        Log.Information(
            "Single instance: another copy handed over {Requests} torrent(s), {Ignored} ignored item(s)",
            input.Requests.Count, input.IgnoredCount
        );

        if (!input.StartMinimized || !input.IsEmpty) {
            ActivationRequested?.Invoke(this, EventArgs.Empty);
        }

        if (!input.IsEmpty) {
            ArgumentsReceived?.Invoke(this, new ArgumentsReceivedEventArgs(input));
        }
    }
}
