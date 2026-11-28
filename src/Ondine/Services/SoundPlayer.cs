using System.Runtime.InteropServices;
using Serilog;

namespace Oire.Ondine.Services;

/// <summary>
/// Plays the WAV files in the <c>sounds</c> folder next to ondine.exe through winmm's <c>PlaySound</c>: wxKit has
/// no sound class. Playing never blocks, and a missing file stays silent, logged once.
/// </summary>
internal sealed class SoundPlayer: ISoundPlayer {
    private const uint SndAsync = 0x0001;
    private const uint SndNoDefault = 0x0002;
    private const uint SndFileName = 0x00020000;

    private static readonly ILogger Logger = Log.ForContext<SoundPlayer>();

    private readonly string _folder;
    private readonly HashSet<SoundEvent> _missing = [];
    private readonly Lock _lock = new();

    /// <param name="folder">Where the WAV files are; by default the <c>sounds</c> folder next to ondine.exe.</param>
    public SoundPlayer(string? folder = null) => _folder = folder ?? DefaultFolder;

    /// <summary>The <c>sounds</c> folder next to ondine.exe.</summary>
    public static string DefaultFolder => Path.Combine(AppContext.BaseDirectory, "sounds");

    /// <summary>The file name of <paramref name="sound"/>'s WAV: <c>vpn-lost.wav</c>.</summary>
    public static string FileName(SoundEvent sound) => sound switch {
        SoundEvent.Finished => "finished.wav",
        SoundEvent.VpnLost => "vpn-lost.wav",
        SoundEvent.VpnBack => "vpn-back.wav",
        SoundEvent.Error => "error.wav",
        SoundEvent.Metered => "metered.wav",
        _ => throw new ArgumentOutOfRangeException(nameof(sound), sound, "Not a background event."),
    };

    /// <summary>The full path of <paramref name="sound"/>'s WAV.</summary>
    public string PathOf(SoundEvent sound) => Path.Combine(_folder, FileName(sound));

    public void Play(SoundEvent sound) {
        var path = PathOf(sound);
        if (!File.Exists(path)) {
            LogMissingOnce(sound, path);
            return;
        }

        try {
            // SND_NODEFAULT: a file Windows can't play stays silent, rather than playing the default beep.
            if (!PlaySound(path, 0, SndFileName | SndAsync | SndNoDefault)) {
                Logger.Warning("Sounds: {Path} couldn't be played", path);
            }
        } catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException) {
            Logger.Warning(ex, "Sounds: winmm isn't available");
        }
    }

    private void LogMissingOnce(SoundEvent sound, string path) {
        lock (_lock) {
            if (!_missing.Add(sound)) {
                return;
            }
        }

        Logger.Warning("Sounds: {Path} is missing, so {Sound} plays nothing", path, sound);
    }

    [DllImport("winmm.dll", EntryPoint = "PlaySoundW", CharSet = CharSet.Unicode, ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool PlaySound(string sound, nint module, uint flags);
}
