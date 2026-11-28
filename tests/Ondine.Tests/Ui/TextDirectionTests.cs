using AwesomeAssertions;
using WxKit;

namespace Oire.Ondine.Tests.Ui;

/// <summary>
/// Every window, and every control in it, is laid out right to left in Hebrew and left to right in English: a
/// window takes its direction when it's made, from the language put in force before it.
/// </summary>
public sealed class TextDirectionTests {
    public static TheoryData<string, string> Windows() => WindowCatalog.NamesIn("en", "he");

    [Theory]
    [MemberData(nameof(Windows))]
    public Task EveryWindow_FollowsTheLanguagesDirection(string language, string window) =>
        WindowCatalog.Run(window, language, show: false, (entry, built) => {
            var expected = language == "he" ? LayoutDirection.RightToLeft : LayoutDirection.LeftToRight;

            built.LayoutDirection.Should().Be(expected, $"{entry.Name} in {language}");
            WindowTree.Visible(built)
                .Where(control => control.LayoutDirection != expected)
                .Select(control => $"{WindowTree.Describe(control)}: {control.LayoutDirection}")
                .Should().BeEmpty($"every control of {entry.Name} is laid out {expected} in {language}");
        });
}
