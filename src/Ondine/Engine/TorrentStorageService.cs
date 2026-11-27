using System.Text.Json;
using MonoTorrent;
using MonoTorrent.Client;
using Serilog;

namespace Oire.Ondine.Engine;

/// <summary>
/// What Ondine keeps of its torrents in the data folder: the list (<c>torrents.json</c>), copies of the
/// <c>.torrent</c> files that were added (<c>torrents\&lt;id&gt;.torrent</c>), and MonoTorrent's cache of
/// metadata and fast-resume data (<c>cache\</c>).
/// </summary>
/// <remarks>
/// The list is written through a temporary file, so a crash while saving leaves the previous one. A damaged
/// list is kept as <c>torrents.json.bak</c> and replaced by an empty one. A list that exists but can't be
/// read is never overwritten in that session.
/// </remarks>
internal sealed class TorrentStorageService {
    /// <summary>The name of the torrent list in the data folder.</summary>
    public const string ListFileName = "torrents.json";

    /// <summary>The folder in the data folder that holds the copies of added <c>.torrent</c> files.</summary>
    public const string TorrentsFolderName = "torrents";

    /// <summary>The folder in the data folder that holds MonoTorrent's cache.</summary>
    public const string CacheFolderName = "cache";

    private const string BackupSuffix = ".bak";
    private const string TorrentExtension = ".torrent";

    private readonly ILogger _logger;
    private readonly Lock _lock = new();
    private readonly EngineSettings _cacheLayout;
    private bool _savesBlocked;

    /// <param name="dataFolder">The data folder, <c>%APPDATA%\Oire\Ondine</c> in the app.</param>
    /// <param name="logger">Where problems are logged; Serilog's global logger when null.</param>
    public TorrentStorageService(string dataFolder, ILogger? logger = null) {
        ArgumentException.ThrowIfNullOrEmpty(dataFolder);
        DataFolder = Path.GetFullPath(dataFolder);
        _logger = (logger ?? Log.Logger).ForContext<TorrentStorageService>();

        // MonoTorrent names its cache files itself; its settings say where they are.
        _cacheLayout = new EngineSettingsBuilder { CacheDirectory = CacheDirectory }.ToSettings();
    }

    public string DataFolder { get; }

    /// <summary>The torrent list, <c>torrents.json</c>.</summary>
    public string ListFile => Path.Combine(DataFolder, ListFileName);

    /// <summary>Where the copies of added <c>.torrent</c> files are kept.</summary>
    public string TorrentsFolder => Path.Combine(DataFolder, TorrentsFolderName);

    /// <summary>MonoTorrent's cache folder, for metadata and fast-resume data.</summary>
    public string CacheDirectory => Path.Combine(DataFolder, CacheFolderName);

    /// <summary>
    /// The stored torrents in the order they were added. A missing list gives none. Entries that can't be
    /// used (no Id, no source, a missing <c>.torrent</c> copy, an Id seen before) are skipped and logged.
    /// </summary>
    public IReadOnlyList<StoredTorrent> Load() {
        lock (_lock) {
            var list = ReadList();

            if (list is null) {
                return [];
            }

            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var usable = new List<StoredTorrent>();

            // A list written by hand may say "torrents": null.
            foreach (var torrent in list.Torrents ?? []) {
                if (Problem(torrent) is { } problem) {
                    _logger.Warning("Skipped stored torrent {Id}: {Problem}", torrent?.Id, problem);
                    continue;
                }

                if (!seen.Add(torrent!.Id)) {
                    _logger.Warning("Skipped stored torrent {Id}: it's listed twice", torrent.Id);
                    continue;
                }

                // A list written by hand may say "skippedFiles": null.
                usable.Add(torrent.SkippedFiles is null ? torrent with { SkippedFiles = [] } : torrent);
            }

            return usable;
        }
    }

    /// <summary>Writes the list through a temporary file.</summary>
    /// <returns>Whether it was written.</returns>
    public bool Save(IEnumerable<StoredTorrent> torrents) {
        ArgumentNullException.ThrowIfNull(torrents);
        var list = new StoredTorrentList { Torrents = [.. torrents] };

        lock (_lock) {
            if (_savesBlocked) {
                _logger.Warning("The torrent list wasn't saved: {Path} couldn't be read, so it's left alone", ListFile);
                return false;
            }

            try {
                WriteThroughTemporaryFile(ListFile, JsonSerializer.SerializeToUtf8Bytes(list, TorrentStorageJsonContext.Default.StoredTorrentList));
                return true;
            } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) {
                _logger.Error(ex, "Couldn't save the torrent list to {Path}", ListFile);
                return false;
            }
        }
    }

    /// <summary>Keeps a copy of an added <c>.torrent</c> file, as <c>torrents\&lt;id&gt;.torrent</c>.</summary>
    /// <returns>The source to store, with the copy's path relative to the data folder.</returns>
    /// <exception cref="IOException">The copy couldn't be written.</exception>
    /// <exception cref="UnauthorizedAccessException">The folder can't be written.</exception>
    public TorrentSource StoreTorrentFile(string id, byte[] contents) {
        ArgumentException.ThrowIfNullOrEmpty(id);
        ArgumentNullException.ThrowIfNull(contents);
        var relative = Path.Combine(TorrentsFolderName, id + TorrentExtension);
        WriteThroughTemporaryFile(Path.Combine(DataFolder, relative), contents);
        return TorrentSource.FromFile(relative);
    }

    /// <summary>The full path of a stored <c>.torrent</c> copy.</summary>
    public string PathOf(TorrentSource source) {
        ArgumentNullException.ThrowIfNull(source);
        return Path.GetFullPath(Path.Combine(DataFolder, source.Value));
    }

    /// <summary>
    /// Deletes what's kept of a removed torrent: its <c>.torrent</c> copy and its cache entries (metadata, v2
    /// piece hashes and fast-resume data). Its downloaded files are not touched here.
    /// </summary>
    public void Delete(string id, InfoHashes hashes) {
        ArgumentException.ThrowIfNullOrEmpty(id);
        ArgumentNullException.ThrowIfNull(hashes);
        var paths = new List<string> { Path.Combine(TorrentsFolder, id + TorrentExtension) };

        // MonoTorrent names a torrent's cache files after its v1 or its v2 hash, depending on the file.
        foreach (var hash in new[] { hashes.V1, hashes.V2 }.OfType<InfoHash>()) {
            var hex = hash.ToHex();
            paths.Add(Path.Combine(_cacheLayout.MetadataCacheDirectory, hex + TorrentExtension));
            paths.Add(Path.Combine(_cacheLayout.MetadataCacheDirectory, hex + ".v2hashes"));
            paths.Add(Path.Combine(_cacheLayout.FastResumeCacheDirectory, hex + ".fresume"));
        }

        foreach (var path in paths.Distinct(StringComparer.OrdinalIgnoreCase)) {
            try {
                File.Delete(path);
            } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) {
                _logger.Warning(ex, "Couldn't delete {Path} of the removed torrent {Id}", path, id);
            }
        }
    }

    /// <summary>The list on disk, or null when there's none or it can't be used.</summary>
    private StoredTorrentList? ReadList() {
        byte[] bytes;

        try {
            bytes = File.ReadAllBytes(ListFile);
        } catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException) {
            return null;
        } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) {
            _logger.Error(ex, "Couldn't read the torrent list {Path}; it won't be overwritten", ListFile);
            _savesBlocked = true;
            return null;
        }

        try {
            return JsonSerializer.Deserialize(bytes, TorrentStorageJsonContext.Default.StoredTorrentList)
                ?? throw new JsonException("The torrent list is null.");
        } catch (JsonException ex) {
            _logger.Error(ex, "The torrent list {Path} is damaged; it's kept as {Backup} and replaced by an empty one",
                ListFile, ListFile + BackupSuffix);
            ReplaceDamagedList();
            return null;
        }
    }

    private void ReplaceDamagedList() {
        try {
            File.Copy(ListFile, ListFile + BackupSuffix, overwrite: true);
            WriteThroughTemporaryFile(
                ListFile,
                JsonSerializer.SerializeToUtf8Bytes(new StoredTorrentList(), TorrentStorageJsonContext.Default.StoredTorrentList)
            );
        } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) {
            _logger.Error(ex, "Couldn't set the damaged torrent list {Path} aside; it won't be overwritten", ListFile);
            _savesBlocked = true;
        }
    }

    /// <summary>Why a stored torrent can't be used, or null when it can.</summary>
    private string? Problem(StoredTorrent? torrent) {
        if (torrent is null || String.IsNullOrWhiteSpace(torrent.Id)) {
            return "it has no Id";
        }

        if (torrent.Source is not { } source || String.IsNullOrWhiteSpace(source.Value)) {
            return "it has no source";
        }

        if (String.IsNullOrWhiteSpace(torrent.SaveFolder)) {
            return "it has no save folder";
        }

        if (source.Kind == TorrentSourceKind.File && !File.Exists(PathOf(source))) {
            return $"its torrent file {PathOf(source)} is missing";
        }

        return null;
    }

    /// <summary>
    /// Writes <paramref name="contents"/> to a temporary file beside <paramref name="path"/>, then moves it over
    /// <paramref name="path"/>, so a failure leaves the previous file whole and no temporary file behind.
    /// </summary>
    private static void WriteThroughTemporaryFile(string path, byte[] contents) {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temporary = $"{path}.{Guid.NewGuid():N}.tmp";

        try {
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None)) {
                stream.Write(contents);
                stream.Flush(flushToDisk: true);
            }

            File.Move(temporary, path, overwrite: true);
        } catch {
            try {
                File.Delete(temporary);
            } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) {
                // The temporary file stays; the original error is the one that matters.
            }

            throw;
        }
    }
}
