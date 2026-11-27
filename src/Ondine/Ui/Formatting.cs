using System.Globalization;
using Oire.Ondine.Engine;
using static WxKit.Gettext;

namespace Oire.Ondine.Ui;

/// <summary>
/// How numbers, sizes, times and statuses are written in the interface, in the interface language's culture:
/// sizes and speeds in 1024-based units written KB, MB, GB and KB/s, as Windows Explorer writes them.
/// </summary>
internal static class Formatting {
    private const double Kilobyte = 1024;

    /// <summary>A size, such as "1.5 MB" or "512 bytes", with up to three significant digits.</summary>
    /// <remarks>The engine's own messages ("needs 18 GB") use the same words.</remarks>
    public static string Size(long bytes) => EngineText.Size(bytes);

    /// <summary>A transfer rate in bytes per second, from "0 KB/s" up, such as "1.5 MB/s".</summary>
    public static string Speed(long bytesPerSecond) {
        var value = Math.Max(bytesPerSecond, 0) / Kilobyte;
        var unit = 1;

        while (value >= Kilobyte && unit < 3) {
            value /= Kilobyte;
            unit++;
        }

        var number = Number(value);

        return unit switch {
            1 => _("{0} KB/s", number),
            2 => _("{0} MB/s", number),
            _ => _("{0} GB/s", number),
        };
    }

    /// <summary>How much is done, from 0 to 1, as a percentage: "0%", "45.3%", "100%".</summary>
    public static string Percent(double fraction) {
        var clamped = Double.IsFinite(fraction) ? Math.Clamp(fraction, 0, 1) : 0;
        var whole = clamped is 0 or 1;
        return clamped.ToString(whole ? "P0" : "P1", CultureInfo.CurrentCulture);
    }

    /// <summary>
    /// The time left, in its two largest units ("2 hours 5 minutes", "45 seconds"), or "Unknown" when it can't be
    /// told.
    /// </summary>
    public static string TimeLeft(TimeSpan? timeLeft) {
        if (timeLeft is not { } time) {
            return _("Unknown");
        }

        if (time < TimeSpan.Zero) {
            time = TimeSpan.Zero;
        }

        var days = (long)time.TotalDays;

        if (days > 0) {
            return Join(Days(days), time.Hours > 0 ? Hours(time.Hours) : null);
        }

        if (time.Hours > 0) {
            return Join(Hours(time.Hours), time.Minutes > 0 ? Minutes(time.Minutes) : null);
        }

        if (time.Minutes > 0) {
            return Join(Minutes(time.Minutes), time.Seconds > 0 ? Seconds(time.Seconds) : null);
        }

        return Seconds(time.Seconds);
    }

    /// <summary>A ratio with two decimals, such as "1.25".</summary>
    public static string Ratio(double ratio) =>
        (Double.IsFinite(ratio) ? Math.Max(ratio, 0) : 0).ToString("0.00", CultureInfo.CurrentCulture);

    /// <summary>A whole number, with the culture's digit grouping.</summary>
    public static string Count(long count) => count.ToString("N0", CultureInfo.CurrentCulture);

    /// <summary>The word the list shows for <paramref name="status"/>; the same words as Ondine Web.</summary>
    public static string Status(TorrentStatus status) => status switch {
        TorrentStatus.FetchingDetails => _("Fetching details"),
        TorrentStatus.Checking => _("Checking"),
        TorrentStatus.Queued => _("Queued"),
        TorrentStatus.Downloading => _("Downloading"),
        TorrentStatus.Seeding => _("Seeding"),
        TorrentStatus.Paused => _("Paused"),
        TorrentStatus.PausedMetered => _("Paused (metered network)"),
        TorrentStatus.BlockedByVpn => _("Blocked by VPN"),
        _ => _("Error"),
    };

    /// <summary>The status of <paramref name="torrent"/>, with the reason after an error: "Error: Disk full".</summary>
    public static string Status(TorrentInfo torrent) {
        ArgumentNullException.ThrowIfNull(torrent);
        return torrent.Status == TorrentStatus.Error && !String.IsNullOrWhiteSpace(torrent.ErrorText)
            ? _("Error: {0}", torrent.ErrorText)
            : Status(torrent.Status);
    }

    /// <summary>
    /// What a Show filter is called in the list's name and the announcements: "Seeding", "With errors".
    /// </summary>
    public static string FilterName(ListFilter filter) => filter switch {
        ListFilter.Downloading => _("Downloading"),
        ListFilter.Seeding => _("Seeding"),
        ListFilter.Paused => _("Paused"),
        ListFilter.WithErrors => _("With errors"),
        _ => _("All"),
    };

    /// <summary>A date and time in the interface language's culture and the local time zone.</summary>
    public static string Date(DateTimeOffset time) =>
        time.ToLocalTime().ToString("f", CultureInfo.CurrentCulture);

    /// <summary>How a tracker's last request went: "Working", "Offline".</summary>
    public static string Status(TrackerStatus status) => status switch {
        TrackerStatus.Connecting => _("Connecting"),
        TrackerStatus.Working => _("Working"),
        TrackerStatus.Offline => _("Offline"),
        TrackerStatus.InvalidResponse => _("Invalid response"),
        _ => _("Not contacted yet"),
    };

    /// <summary>
    /// One tracker as the Details dialog lists it: its address and status, and the tracker's own message when it
    /// sent one: "udp://tracker.example.org:1337/announce: Offline".
    /// </summary>
    public static string Tracker(TrackerDetails tracker) {
        ArgumentNullException.ThrowIfNull(tracker);
        return tracker.Message is { } message
            // TRANSLATORS: A tracker's address, its status, then the message the tracker itself sent.
            ? _("{0}: {1} ({2})", tracker.Url, Status(tracker.Status), message)
            // TRANSLATORS: A tracker's address, then its status.
            : _("{0}: {1}", tracker.Url, Status(tracker.Status));
    }

    /// <summary>Who opened a peer connection: "Incoming" or "Outgoing".</summary>
    public static string Direction(PeerDirection direction) =>
        direction == PeerDirection.Incoming ? _("Incoming") : _("Outgoing");

    /// <summary>"Yes" or "No".</summary>
    public static string YesNo(bool value) => value ? _("Yes") : _("No");

    private static string Number(double value) {
        var format = value >= 100 ? "0" : value >= 10 ? "0.#" : "0.##";
        return value.ToString(format, CultureInfo.CurrentCulture);
    }

    private static string Join(string first, string? second) => second is null
        ? first
        // TRANSLATORS: Two parts of a time left, the larger first: "2 hours 5 minutes".
        : _("{0} {1}", first, second);

    private static string Days(long days) => _n("{0} day", "{0} days", days, days);

    private static string Hours(int hours) => _n("{0} hour", "{0} hours", hours, hours);

    private static string Minutes(int minutes) => _n("{0} minute", "{0} minutes", minutes, minutes);

    private static string Seconds(int seconds) => _n("{0} second", "{0} seconds", seconds, seconds);
}
