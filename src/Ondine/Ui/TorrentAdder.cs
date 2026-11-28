using Oire.Ondine.Engine;
using Oire.Ondine.Services;
using Serilog;
using static WxKit.Gettext;

namespace Oire.Ondine.Ui;

/// <summary>
/// Adds what the user handed Ondine (pasted, opened, dropped, or passed on by another program) through the torrent
/// service, one torrent at a time, and sums it up in one <see cref="AddSummary"/>: what was added, what was
/// already in the list, what couldn't be added and why, and the torrent to focus.
/// </summary>
/// <remarks>
/// Plain logic over <see cref="ITorrentService"/>; the window shows the Add torrent dialog through the prompt it
/// passes in. Each await resumes where it started, so on the GUI thread the prompt is shown there too.
/// </remarks>
internal sealed class TorrentAdder {
    private static readonly ILogger Logger = Log.ForContext<TorrentAdder>();
    private readonly ITorrentService _torrents;
    private ParsedInput? _initial;

    /// <param name="torrents">The torrent service.</param>
    /// <param name="initial">
    /// What Ondine itself was started with, added once by <see cref="AddInitialAsync"/>.
    /// </param>
    public TorrentAdder(ITorrentService torrents, ParsedInput? initial = null) {
        _torrents = torrents ?? throw new ArgumentNullException(nameof(torrents));
        _initial = initial is { IsEmpty: false } ? initial : null;
    }

    /// <summary>
    /// Adds what Ondine was started with, the first time it's called; later calls add nothing, so a rebuilt main
    /// window can't add them twice.
    /// </summary>
    public Task<AddSummary> AddInitialAsync(string folder, Func<AddPrompt, AddChoice?>? prompt = null) {
        var initial = Interlocked.Exchange(ref _initial, null);
        return initial is null ? Task.FromResult(AddSummary.Empty) : AddAsync(initial, folder, prompt);
    }

    /// <summary>Adds every request in <paramref name="input"/>, in turn.</summary>
    /// <param name="input">The torrents to add, and how many items were ignored.</param>
    /// <param name="folder">The download folder, used unless the prompt picks another.</param>
    /// <param name="prompt">
    /// Asks where to save each torrent and which files to download, returning null to skip it; null adds every
    /// torrent to <paramref name="folder"/> with all its files.
    /// </param>
    public async Task<AddSummary> AddAsync(ParsedInput input, string folder, Func<AddPrompt, AddChoice?>? prompt = null) {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(folder);
        List<AddResult> added = [];
        List<AddResult> present = [];
        List<AddResult> refused = [];
        var skipped = 0;
        var count = input.Requests.Count;

        for (var index = 0; index < count; index++) {
            var request = input.Requests[index];

            // Resumes on the GUI thread, where the next prompt is shown.
            var result = await AddOneAsync(request, index + 1, count, folder, prompt).ConfigureAwait(true);

            switch (result?.Outcome) {
                case null:
                    skipped++;
                    break;
                case AddOutcome.Added:
                    added.Add(result);
                    break;
                case AddOutcome.AlreadyPresent:
                    present.Add(result);
                    break;
                default:
                    refused.Add(result);
                    break;
            }
        }

        Logger.Information(
            "Added {Added} torrent(s); {Present} already present, {Refused} refused, {Ignored} ignored, {Skipped} skipped",
            added.Count, present.Count, refused.Count, input.IgnoredCount, skipped
        );

        return new AddSummary {
            Added = added,
            AlreadyPresent = present,
            Refused = refused,
            Ignored = input.IgnoredCount,
            Canceled = skipped,
        };
    }

    /// <returns>The service's result, or null when the user skipped the torrent.</returns>
    private async Task<AddResult?> AddOneAsync(
        AddRequest request,
        int position,
        int count,
        string folder,
        Func<AddPrompt, AddChoice?>? prompt
    ) {
        try {
            var target = folder;
            IReadOnlySet<int>? skippedFiles = null;

            if (prompt is not null) {
                IReadOnlyList<TorrentFileEntry>? files = null;
                string name;

                if (request.Kind == AddRequestKind.TorrentFile) {
                    var info = await _torrents.ReadTorrentFileAsync(request.Value).ConfigureAwait(true);
                    if (!info.IsValid) {
                        return AddResult.Invalid(info.Reason!);
                    }

                    name = info.Name;
                    files = info.Files;
                } else {
                    name = InputParser.MagnetName(request.Value) ?? _("Magnet link");
                }

                if (prompt(new AddPrompt(request, name, files, position, count, folder)) is not { } choice) {
                    return null;
                }

                target = choice.Folder;
                skippedFiles = choice.SkippedFiles;
            }

            return request.Kind == AddRequestKind.Magnet
                ? await _torrents.AddMagnetAsync(request.Value, target).ConfigureAwait(true)
                : await _torrents.AddTorrentFileAsync(request.Value, target, skippedFiles).ConfigureAwait(true);
        } catch (Exception ex) when (ex is not OperationCanceledException) {
            Logger.Error(ex, "Adding a {Kind} failed", request.Kind);
            var item = request.Kind == AddRequestKind.TorrentFile
                ? Path.GetFileName(request.Value)
                : _("the magnet link");
            return AddResult.Invalid(_("Can't add {0}.", item));
        }
    }
}
