using AwesomeAssertions;

namespace Oire.Ondine.Tests.Ui;

/// <summary>
/// Captures every window, shown, to <c>artifacts/screenshots/&lt;language&gt;/&lt;window&gt;.png</c> at the
/// repository's root, in English and in Hebrew, for a look at alignment and spacing after a change to a window. They
/// run only on request: <c>dotnet test --project tests/Ondine.Tests -- --filter-trait "Category=Screenshots"</c>.
/// </summary>
[Trait("Category", "Screenshots")]
public sealed class ScreenshotTests {
    public static TheoryData<string, string> Windows() => WindowCatalog.NamesIn("en", "he");

    [Theory]
    [MemberData(nameof(Windows))]
    public Task EveryWindow_IsCaptured(string language, string window) =>
        WindowCatalog.Run(window, language, show: true, (entry, built) => {
            var folder = Path.Combine(RepositoryRoot(), "artifacts", "screenshots", language);
            Directory.CreateDirectory(folder);
            var path = Path.Combine(folder, entry.Name + ".png");
            File.Delete(path);

            WindowCapture.SaveAsPng(built, path);

            new FileInfo(path).Length.Should().BeGreaterThan(0, $"{entry.Name} in {language} was saved to {path}");
        });

    /// <summary>The folder that holds <c>Ondine.slnx</c>, above the test program's own.</summary>
    private static string RepositoryRoot() {
        for (var folder = new DirectoryInfo(AppContext.BaseDirectory); folder is not null; folder = folder.Parent) {
            if (File.Exists(Path.Combine(folder.FullName, "Ondine.slnx"))) {
                return folder.FullName;
            }
        }

        throw new DirectoryNotFoundException("No Ondine.slnx above " + AppContext.BaseDirectory);
    }
}
