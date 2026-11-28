using Oire.Ondine.Engine;
using Oire.Ondine.KillSwitch;
using Oire.Ondine.Services.Configuration;

namespace Oire.Ondine.Services;

/// <summary>
/// Maps the user's settings onto the engine's own records, so nothing in <c>Engine/</c> depends on how settings
/// are stored.
/// </summary>
internal static class SettingsMapper {
    /// <summary>Bytes in a KB, as the limits in Settings count them.</summary>
    internal const int BytesPerKB = (int)EngineText.Kilobyte;

    /// <summary>
    /// The engine options for <paramref name="settings"/>: the Connection page, and "Reserve disk space when
    /// adding" from the General page.
    /// </summary>
    public static EngineOptions ToEngineOptions(AppSettings settings) {
        ArgumentNullException.ThrowIfNull(settings);
        var connection = settings.Connection;

        return new EngineOptions {
            Port = connection.Port,
            MaximumConnections = connection.MaxConnections,
            MaximumDownloadRate = ToBytesPerSecond(connection.DownloadLimitKBps),
            MaximumUploadRate = ToBytesPerSecond(connection.UploadLimitKBps),
            ReserveDiskSpace = settings.General.ReserveDiskSpace,
        };
    }

    /// <summary>The seeding goal chosen on the Connection page.</summary>
    public static SeedingGoal ToSeedingGoal(ConnectionSettings connection) {
        ArgumentNullException.ThrowIfNull(connection);
        var goal = connection.SeedingGoal;

        return goal.Kind switch {
            SeedingGoalKind.Ratio => SeedingGoal.AtRatio(goal.Ratio),
            SeedingGoalKind.SeedingTime => SeedingGoal.After(TimeSpan.FromHours(goal.Hours)),
            _ => SeedingGoal.Never,
        };
    }

    /// <summary>The active-torrent limits from the Connection page; 0, or less, is no limit.</summary>
    public static RunLimits ToRunLimits(ConnectionSettings connection) {
        ArgumentNullException.ThrowIfNull(connection);

        return new RunLimits {
            MaximumActiveDownloads = Math.Max(connection.MaxActiveDownloads, 0),
            MaximumActiveSeeds = Math.Max(connection.MaxActiveSeeds, 0),
        };
    }

    /// <summary>Whether torrents pause on metered networks, from the Connection page.</summary>
    public static bool ToPauseOnMetered(ConnectionSettings connection) {
        ArgumentNullException.ThrowIfNull(connection);
        return connection.PauseOnMetered;
    }

    /// <summary>The kill switch options from the VPN protection page.</summary>
    public static KillSwitchOptions ToKillSwitchOptions(VpnSettings vpn) {
        ArgumentNullException.ThrowIfNull(vpn);

        return new KillSwitchOptions {
            Enabled = vpn.Enabled,
            AdapterName = vpn.AdapterName,
            AdapterId = vpn.AdapterId,
            AutoResume = vpn.AutoResume,
        };
    }

    /// <summary>A limit in KB/s as bytes per second; 0 stays 0, unlimited, and a huge one stops at the most.</summary>
    internal static int ToBytesPerSecond(int kilobytesPerSecond) =>
        (int)Math.Clamp((long)kilobytesPerSecond * BytesPerKB, 0, Int32.MaxValue);
}
