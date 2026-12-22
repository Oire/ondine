using System.Text.RegularExpressions;
using AwesomeAssertions;
using Oire.Ondine.Services;
using Oire.Ondine.Utils;

namespace Oire.Ondine.Tests.Services;

/// <summary>
/// Help, then User manual opens the manual in the interface language, else the English one; and every language's
/// manual reaches the output folder as a page a screen reader can read.
/// </summary>
public sealed partial class ManualLocatorTests {
    private const string AppFolder = @"C:\Ondine";

    private static string Manual(string language) =>
        Path.Combine(AppFolder, ManualLocator.HelpFolderName, language, ManualLocator.ManualFileName);

    /// <summary>
    /// Finds the manual for <paramref name="language"/> when only the manuals of <paramref name="existing"/> are
    /// there.
    /// </summary>
    private static string? Find(string? language, params string[] existing) {
        var manuals = existing.Select(Manual).ToHashSet(StringComparer.OrdinalIgnoreCase);

        return ManualLocator.Find(AppFolder, language, manuals.Contains);
    }

    [Fact]
    public void Find_PrefersTheInterfaceLanguage() =>
        Find("fr", "fr", "en").Should().Be(Manual("fr"));

    [Fact]
    public void Find_FallsBackToEnglish() =>
        Find("fr", "en", "de").Should().Be(Manual("en"));

    [Fact]
    public void Find_WithNoManual_IsNull() =>
        Find("fr", "de").Should().BeNull();

    [Fact]
    public void Find_WithNoHelpFolder_IsNull() =>
        ManualLocator.Find(Path.Combine(Path.GetTempPath(), "ondine-" + Guid.NewGuid().ToString("N")), "fr")
            .Should().BeNull();

    [Fact]
    public void Find_InARealFolder_ChecksTheFiles() {
        var folder = Path.Combine(Path.GetTempPath(), "ondine-manual-" + Guid.NewGuid().ToString("N"));
        var english = Path.Combine(folder, ManualLocator.HelpFolderName, "en", ManualLocator.ManualFileName);
        Directory.CreateDirectory(Path.GetDirectoryName(english)!);
        File.WriteAllText(english, "<!DOCTYPE html>");

        try {
            ManualLocator.Find(folder, "de").Should().Be(english);
        } finally {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public void Candidates_LookInTheLanguagesFolderThenEnglish() =>
        ManualLocator.Candidates(AppFolder, "he").Should().Equal(Manual("he"), Manual("en"));

    [Fact]
    public void Candidates_ForEnglish_HaveNoRepeats() =>
        ManualLocator.Candidates(AppFolder, "en").Should().Equal(Manual("en"));

    [Fact]
    public void Candidates_ForARegionalCode_UseItsLanguage() =>
        ManualLocator.Candidates(AppFolder, "fr-CA").Should().Equal(Manual("fr"), Manual("en"));

    /// <summary>"System" is a setting, not a language; anything else Ondine doesn't ship can't name a folder.</summary>
    [Theory]
    [InlineData("System")]
    [InlineData("")]
    [InlineData(null)]
    [InlineData("xx")]
    [InlineData(@"..\..\Windows")]
    public void Candidates_ForWhatIsNotAShippedLanguage_AreOnlyEnglish(string? language) =>
        ManualLocator.Candidates(AppFolder, language).Should().Equal(Manual("en"));

    public static TheoryData<string> SupportedLanguages => [.. LanguageList.SupportedCodes];

    [Theory]
    [MemberData(nameof(SupportedLanguages))]
    public void EachManual_IsCopiedToTheOutput(string language) =>
        ManualLocator.Find(AppContext.BaseDirectory, language).Should().Be(OutputManual(language),
            "the build copies help\\{0}\\manual.html next to ondine.exe", language);

    /// <summary>
    /// The page says its language, and Hebrew its direction, so a screen reader reads it in the right voice; it has a
    /// title and one main heading.
    /// </summary>
    [Theory]
    [MemberData(nameof(SupportedLanguages))]
    public void EachManual_IsAnAccessiblePage(string language) {
        var html = File.ReadAllText(OutputManual(language));

        html.Should().StartWith("<!DOCTYPE html>");
        var root = HtmlElement().Match(html);
        root.Success.Should().BeTrue("the page has an <html> element");
        Attribute(root.Value, "lang").Should().Be(language);
        // Hebrew is the one right-to-left language Ondine ships.
        Attribute(root.Value, "dir").Should().Be(language == "he" ? "rtl" : "ltr");
        Title().Match(html).Groups["text"].Value.Trim().Should()
            .NotBeEmpty("the browser's tab and title bar name the page");
        MainHeading().Matches(html).Should().ContainSingle("the page has one main heading");
    }

    /// <summary>
    /// Ondine's icon opens the main heading, with an empty text alternative: the heading already says the name, so a
    /// screen reader skips the picture rather than read the name twice.
    /// </summary>
    [Theory]
    [MemberData(nameof(SupportedLanguages))]
    public void EachManual_ShowsTheIconInItsHeading_WhichScreenReadersSkip(string language) {
        var heading = MainHeadingElement().Match(File.ReadAllText(OutputManual(language)));

        heading.Success.Should().BeTrue();
        var image = ImageElement().Match(heading.Groups["content"].Value);
        image.Success.Should().BeTrue("the heading starts with the icon");
        Attribute(image.Value, "src").Should().Be("../logo.png");
        Attribute(image.Value, "alt").Should().BeEmpty();
        Tag().Replace(heading.Groups["content"].Value, "").Trim().Should().Contain("Ondine");
        File.Exists(Path.Combine(AppContext.BaseDirectory, ManualLocator.HelpFolderName, "logo.png")).Should()
            .BeTrue("the build copies help\\logo.png next to the manuals' folders");
    }

    private static string OutputManual(string language) =>
        Path.Combine(AppContext.BaseDirectory, ManualLocator.HelpFolderName, language, ManualLocator.ManualFileName);

    private static string? Attribute(string element, string name) {
        var match = Regex.Match(element, $@"\s{name}=""(?<value>[^""]*)""", RegexOptions.CultureInvariant);
        return match.Success ? match.Groups["value"].Value : null;
    }

    [GeneratedRegex(@"<html\b[^>]*>", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex HtmlElement();

    [GeneratedRegex(@"<title>(?<text>[^<]*)</title>", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Title();

    [GeneratedRegex(@"<h1\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex MainHeading();

    [GeneratedRegex(@"<h1\b[^>]*>(?<content>.*?)</h1>", RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.CultureInvariant)]
    private static partial Regex MainHeadingElement();

    [GeneratedRegex(@"^\s*<img\b[^>]*>", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ImageElement();

    [GeneratedRegex(@"<[^>]+>", RegexOptions.CultureInvariant)]
    private static partial Regex Tag();
}
