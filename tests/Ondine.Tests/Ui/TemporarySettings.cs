using Oire.Ondine.Services;
using Oire.Ondine.Services.Configuration;

namespace Oire.Ondine.Tests.Ui;

/// <summary>
/// A <see cref="SettingsService"/> on a <c>settings.json</c> in a temporary folder, deleted when disposed.
/// </summary>
internal sealed class TemporarySettings: IDisposable {
    private readonly string _root = Path.Combine(Path.GetTempPath(), "OndineTests", Guid.NewGuid().ToString("N"));

    public TemporarySettings(AppSettings? settings = null) {
        Directory.CreateDirectory(_root);
        Service = new SettingsService { OverrideFilePath = Path.Combine(_root, "settings.json") };
        Service.Load();
        if (settings is not null) {
            Service.Update(settings);
        }
    }

    public SettingsService Service { get; }

    /// <summary>The settings as a fresh service reads them back from the file.</summary>
    public AppSettings ReadBack() =>
        new SettingsService { OverrideFilePath = Service.FilePath }.Load();

    public void Dispose() {
        if (Directory.Exists(_root)) {
            Directory.Delete(_root, recursive: true);
        }
    }
}
