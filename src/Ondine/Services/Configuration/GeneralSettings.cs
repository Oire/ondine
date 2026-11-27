using Oire.Ondine.Utils;

namespace Oire.Ondine.Services.Configuration;

/// <summary>The General page of Settings.</summary>
internal sealed record GeneralSettings {
    /// <summary>The <see cref="Language"/> that follows Windows' display language.</summary>
    public const string SystemLanguage = "System";

    /// <summary>The default <see cref="ShowHideHotkey"/>.</summary>
    public const string DefaultHotkey = "Ctrl+Alt+Shift+O";

    /// <summary>The interface language: <see cref="SystemLanguage"/>, or a code such as <c>fr</c>.</summary>
    public string Language { get; set; } = SystemLanguage;

    public bool StartWithWindows { get; set; }

    /// <summary>Whether closing the window hides Ondine in the tray instead of quitting.</summary>
    public bool CloseToTray { get; set; }

    /// <summary>Where torrents are saved unless the user picks another folder; the user's Downloads folder.</summary>
    public string DownloadFolder { get; set; } = KnownFolders.Downloads();

    /// <summary>Whether adding a torrent first asks where to save it and which files to download.</summary>
    public bool AskBeforeAdding { get; set; }

    /// <summary>"Reserve disk space when adding": preallocate files, and refuse torrents that don't fit.</summary>
    public bool ReserveDiskSpace { get; set; } = true;

    /// <summary>The global key that shows or hides Ondine, in words; empty for none.</summary>
    public string ShowHideHotkey { get; set; } = DefaultHotkey;

    public bool CheckForUpdatesOnStartup { get; set; } = true;
}
