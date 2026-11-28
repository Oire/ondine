using AwesomeAssertions;
using App = Oire.Ondine.Utils.Constants.App;

namespace Oire.Ondine.Tests.Utils.Constants;

/// <summary>
/// The data folder layout. Tests go through <see cref="App.DataFolderFor"/> and
/// <see cref="App.SettingsFileFor"/> with a made-up application data folder, so they never touch
/// the real one.
/// </summary>
public class AppConstantsTests {
    private const string AppData = @"C:\Users\Someone\AppData\Roaming";

    [Fact]
    public void DataFolderFor_IsOireOndineUnderTheApplicationDataFolder() {
        App.DataFolderFor(AppData).Should().Be(@"C:\Users\Someone\AppData\Roaming\Oire\Ondine");
    }

    [Fact]
    public void SettingsFileFor_IsSettingsJsonInsideTheDataFolder() {
        var settingsFile = App.SettingsFileFor(AppData);

        settingsFile.Should().Be(@"C:\Users\Someone\AppData\Roaming\Oire\Ondine\settings.json");
        Path.GetDirectoryName(settingsFile).Should().Be(App.DataFolderFor(AppData));
    }

    [Fact]
    public void DataFolderFor_KeepsATrailingSeparatorOutOfThePath() {
        App.DataFolderFor(AppData + @"\").Should().Be(App.DataFolderFor(AppData));
    }

    [Fact]
    public void DataFolder_IsTheDataFolderUnderTheRealApplicationDataFolder() {
        var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);

        App.DataFolder.Should().Be(App.DataFolderFor(appData));
        App.SettingsFile.Should().Be(App.SettingsFileFor(appData));
    }
}
