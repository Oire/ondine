namespace Oire.Ondine.Services;

/// <summary>
/// Finds the torrents to add in what Ondine is given: its command-line arguments, the text or the files on the
/// clipboard, or files dropped on the window. Magnet links (<c>urn:btih:</c> or <c>urn:btmh:</c>) and
/// <c>.torrent</c> files by their extension are kept; everything else is counted as ignored.
/// </summary>
internal static class InputParser {
    /// <summary>The switch the Run entry starts Ondine with: start minimized, or in the tray.</summary>
    public const string MinimizedSwitch = "--minimized";

    private const string MagnetPrefix = "magnet:?";
    private const string TorrentExtension = ".torrent";
    private static readonly string[] HashPrefixes = ["urn:btih:", "urn:btmh:"];
    private static readonly char[] LineBreaks = ['\r', '\n'];

    /// <summary>
    /// Reads command-line arguments, as Ondine gets them from its own start or from a copy started later. Ondine's
    /// own switches are taken out first and never counted as ignored.
    /// </summary>
    /// <param name="arguments">The arguments, without the program's path.</param>
    /// <param name="baseFolder">The folder relative paths are resolved against.</param>
    public static ParsedInput ParseArguments(IEnumerable<string> arguments, string baseFolder) {
        ArgumentNullException.ThrowIfNull(arguments);
        List<AddRequest> requests = [];
        var ignored = 0;
        var minimized = false;

        foreach (var argument in arguments) {
            var item = Clean(argument);
            if (item.Length == 0) {
                continue;
            }

            if (String.Equals(item, MinimizedSwitch, StringComparison.OrdinalIgnoreCase)) {
                minimized = true;
            } else if (IsMagnetLink(item)) {
                requests.Add(AddRequest.Magnet(item));
            } else if (IsTorrentFile(item) && FullPath(item, baseFolder) is { } path) {
                requests.Add(AddRequest.TorrentFile(path));
            } else {
                ignored++;
            }
        }

        return new ParsedInput(requests, ignored, minimized);
    }

    /// <summary>
    /// Reads text, such as the clipboard's: one magnet link, or several on lines of their own. Each other line
    /// that isn't blank counts as ignored; no text at all is <see cref="ParsedInput.Empty"/>.
    /// </summary>
    public static ParsedInput ParseText(string? text) {
        if (String.IsNullOrWhiteSpace(text)) {
            return ParsedInput.Empty;
        }

        List<AddRequest> requests = [];
        var ignored = 0;

        foreach (var line in text.Split(LineBreaks, StringSplitOptions.RemoveEmptyEntries)) {
            var item = Clean(line);
            if (item.Length == 0) {
                continue;
            }

            if (IsMagnetLink(item)) {
                requests.Add(AddRequest.Magnet(item));
            } else {
                ignored++;
            }
        }

        return new ParsedInput(requests, ignored, false);
    }

    /// <summary>
    /// Reads a list of files, such as the clipboard's or those dropped on the window: <c>.torrent</c> files are
    /// kept, whatever the case of their extension, and every other file or folder counts as ignored.
    /// </summary>
    public static ParsedInput ParsePaths(IEnumerable<string>? paths) {
        if (paths is null) {
            return ParsedInput.Empty;
        }

        List<AddRequest> requests = [];
        var ignored = 0;

        foreach (var path in paths) {
            if (String.IsNullOrWhiteSpace(path)) {
                continue;
            }

            if (IsTorrentFile(path) && FullPath(path, Environment.CurrentDirectory) is { } full) {
                requests.Add(AddRequest.TorrentFile(full));
            } else {
                ignored++;
            }
        }

        return new ParsedInput(requests, ignored, false);
    }

    /// <summary>
    /// The arguments with every relative path made full against <paramref name="baseFolder"/>, for handing to a
    /// copy of Ondine that runs in another folder. Switches and magnet links stay as they are.
    /// </summary>
    public static IReadOnlyList<string> WithFullPaths(IEnumerable<string> arguments, string baseFolder) {
        ArgumentNullException.ThrowIfNull(arguments);

        return [
            .. arguments.Select(argument => {
                var item = Clean(argument);

                return item.Length == 0 || item.StartsWith("--", StringComparison.Ordinal) || IsMagnetLink(item)
                    ? argument
                    : FullPath(item, baseFolder) ?? argument;
            }),
        ];
    }

    /// <summary>
    /// Whether <paramref name="text"/> is a magnet link with a BitTorrent hash: an <c>xt</c> parameter (or
    /// <c>xt.1</c> and so on) holding <c>urn:btih:</c> or <c>urn:btmh:</c> and a value.
    /// </summary>
    public static bool IsMagnetLink(string text) {
        ArgumentNullException.ThrowIfNull(text);
        if (!text.StartsWith(MagnetPrefix, StringComparison.OrdinalIgnoreCase)) {
            return false;
        }

        foreach (var parameter in text[MagnetPrefix.Length..].Split('&')) {
            var separator = parameter.IndexOf('=', StringComparison.Ordinal);
            if (separator <= 0) {
                continue;
            }

            var key = parameter[..separator];
            if (!String.Equals(key, "xt", StringComparison.OrdinalIgnoreCase)
                && !key.StartsWith("xt.", StringComparison.OrdinalIgnoreCase)) {
                continue;
            }

            var value = Unescape(parameter[(separator + 1)..]);
            if (HashPrefixes.Any(prefix =>
                value.Length > prefix.Length && value.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))) {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// The name a magnet link gives its torrent, from its <c>dn</c> parameter, or null when it gives none. The
    /// torrent's real name is known only once its details arrive.
    /// </summary>
    public static string? MagnetName(string link) {
        ArgumentNullException.ThrowIfNull(link);
        if (!link.StartsWith(MagnetPrefix, StringComparison.OrdinalIgnoreCase)) {
            return null;
        }

        foreach (var parameter in link[MagnetPrefix.Length..].Split('&')) {
            if (!parameter.StartsWith("dn=", StringComparison.OrdinalIgnoreCase)) {
                continue;
            }

            // A form-encoded space is a plus sign.
            var name = Unescape(parameter[3..].Replace('+', ' ')).Trim();
            return name.Length > 0 ? name : null;
        }

        return null;
    }

    private static bool IsTorrentFile(string path) =>
        path.EndsWith(TorrentExtension, StringComparison.OrdinalIgnoreCase)
        && Path.GetFileName(path).Length > TorrentExtension.Length;

    // Spaces around an item, and the quotes a pasted path or link may carry.
    private static string Clean(string? item) => item?.Trim().Trim('"').Trim() ?? String.Empty;

    // Null for something that can't be a path, such as one with characters Windows doesn't allow.
    private static string? FullPath(string path, string baseFolder) {
        try {
            return Path.GetFullPath(path, baseFolder);
        } catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException) {
            return null;
        }
    }

    private static string Unescape(string value) {
        try {
            return Uri.UnescapeDataString(value);
        } catch (UriFormatException) {
            return value;
        }
    }
}
