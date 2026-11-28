using Serilog;

namespace Oire.Ondine;

/// <summary>
/// The order Ondine starts its torrents in, which the kill switch and the metered pause depend on: the torrents of
/// the last session come back first, then the metered-network watch holds or releases them, then the kill switch's
/// first check lets the engine start, when it may. The torrents Ondine was started with are added only after that.
/// </summary>
/// <remarks>
/// Each step that fails is logged, and the next one runs all the same: a failed restore starts Ondine without the
/// last session's torrents, and the kill switch still decides whether anything may start.
/// </remarks>
internal static class StartupSequencer {
    private static readonly ILogger Logger = Log.ForContext(typeof(StartupSequencer));

    /// <summary>Sets the active-torrent limits, then restores the torrents of the last session.</summary>
    /// <param name="setLimits">Puts the active-torrent limits in force.</param>
    /// <param name="restore">Adds the torrents of the last session, starting none.</param>
    /// <returns>
    /// Whether they came back; false when the list couldn't be read, which the user is told, since then nothing added
    /// in this session is kept either.
    /// </returns>
    public static async Task<bool> RestoreAsync(Func<Task> setLimits, Func<Task> restore) {
        ArgumentNullException.ThrowIfNull(setLimits);
        ArgumentNullException.ThrowIfNull(restore);

        try {
            await setLimits().ConfigureAwait(false);
            await restore().ConfigureAwait(false);
            return true;
        } catch (Exception ex) {
            Logger.Error(ex, "App startup: the torrents of the last session couldn't be restored");
            return false;
        }
    }

    /// <summary>
    /// After <paramref name="restore"/>, holds or releases the torrents for a metered network, then lets the kill
    /// switch start the engine when it may.
    /// </summary>
    /// <param name="restore">The restore of the last session's torrents.</param>
    /// <param name="startMetered">Starts the metered-network watch, with its first check.</param>
    /// <param name="startKillSwitch">Starts the kill switch, with its first check.</param>
    public static async Task StartAsync(Task restore, Func<Task> startMetered, Func<Task> startKillSwitch) {
        ArgumentNullException.ThrowIfNull(restore);
        ArgumentNullException.ThrowIfNull(startMetered);
        ArgumentNullException.ThrowIfNull(startKillSwitch);
        await restore.ConfigureAwait(false);

        // Before the first start, so nothing starts on a metered network only to pause a moment later.
        try {
            await startMetered().ConfigureAwait(false);
        } catch (Exception ex) {
            Logger.Error(ex, "App startup: watching for metered networks didn't start");
        }

        try {
            await startKillSwitch().ConfigureAwait(false);
        } catch (Exception ex) {
            Logger.Error(ex, "App startup: the kill switch didn't start");
        }
    }

    /// <summary>
    /// Adds what Ondine was started with once <paramref name="startup"/> is done, so with the kill switch on and the
    /// VPN down they wait as Blocked by VPN. Started on the GUI thread, it goes on there.
    /// </summary>
    /// <param name="startup">The start of the torrents, <see cref="StartAsync"/>.</param>
    /// <param name="addInitial">Adds them; null when there's no window to add them in by then.</param>
    public static async Task AddWhenStartedAsync(Task startup, Func<Task?> addInitial) {
        ArgumentNullException.ThrowIfNull(startup);
        ArgumentNullException.ThrowIfNull(addInitial);
        await startup.ConfigureAwait(true);

        if (addInitial() is { } adding) {
            await adding.ConfigureAwait(true);
        }
    }
}
