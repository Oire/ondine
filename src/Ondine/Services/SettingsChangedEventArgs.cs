using Oire.Ondine.Services.Configuration;

namespace Oire.Ondine.Services;

/// <summary>The settings before and after a change, so each part can tell whether its own section changed.</summary>
internal sealed class SettingsChangedEventArgs(AppSettings previous, AppSettings current): EventArgs {
    public AppSettings Previous { get; } = previous;

    public AppSettings Current { get; } = current;
}
