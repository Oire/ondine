using Oire.Ondine.Services;

namespace Oire.Ondine.Tests.Ui;

/// <summary>An <see cref="IUpdateService"/> that finds what it's told to and records what it's asked.</summary>
internal sealed class FakeUpdateService: IUpdateService {
    /// <summary>An update as the dialog shows it, with release notes over several lines.</summary>
    public static UpdateInfo Sample { get; } = new() {
        Version = "1.1.0.4",
        ReleaseNotes = "New\n\n- Faster starts\n- Pause on metered networks remembers each torrent\n\nFixed\n\n"
            + "- Ctrl+V with several magnet links adds them all",
        Size = 10L * 1024 * 1024,
    };

    /// <summary>What <see cref="CheckAsync"/> returns.</summary>
    public UpdateInfo? Found { get; set; }

    /// <summary>Whether the user asked, for each check.</summary>
    public List<bool> Checks { get; } = [];

    /// <summary>The updates <see cref="DownloadAndInstallAsync"/> was asked to install.</summary>
    public List<UpdateInfo> Installs { get; } = [];

    /// <summary>What installing does; by default it says the installer started.</summary>
    public Func<UpdateInfo, IProgress<double>, CancellationToken, Task<bool>> Install { get; set; } =
        static (_, _, _) => Task.FromResult(true);

    public Task<UpdateInfo?> CheckAsync(bool userAsked) {
        Checks.Add(userAsked);
        return Task.FromResult(Found);
    }

    public Task<bool> DownloadAndInstallAsync(UpdateInfo update, IProgress<double> progress,
        CancellationToken cancellationToken) {
        Installs.Add(update);
        return Install(update, progress, cancellationToken);
    }
}
