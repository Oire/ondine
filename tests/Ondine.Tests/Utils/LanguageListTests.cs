using System.Xml.Linq;
using AwesomeAssertions;
using Oire.Ondine.Tests.Localization;
using Oire.Ondine.Utils;

namespace Oire.Ondine.Tests.Utils;

public class LanguageListTests {
    private static XDocument Project() => XDocument.Load(Path.Combine(PoCatalog.ProjectFolder, "Ondine.csproj"));

    [Fact]
    public void SupportedCodes_AreTheSixLanguages_EnglishFirst() {
        LanguageList.SupportedCodes.Should().Equal("en", "ru", "uk", "fr", "he", "de");
        LanguageList.TranslatedCodes.Should().Equal("ru", "uk", "fr", "he", "de");
    }

    [Fact]
    public void SupportedCodes_MatchSatelliteResourceLanguages() {
        var listed = Project().Descendants("SatelliteResourceLanguages").Single().Value.Split(';');

        listed.Should().BeEquivalentTo(LanguageList.SupportedCodes);
    }

    [Fact]
    public void TranslatedCodes_EachHaveAWxKitCatalogItem() {
        var catalogs = Project().Descendants("WxKitCatalog")
            .Select(item => (Language: (string?)item.Attribute("Language"), Path: (string?)item.Attribute("Include")));

        catalogs.Should().BeEquivalentTo(
            LanguageList.TranslatedCodes.Select(code => (Language: (string?)code, Path: (string?)$"locale/{code}/Ondine.po"))
        );
    }

    [Theory]
    [InlineData("System", null)]
    [InlineData("system", null)]
    [InlineData("", null)]
    [InlineData("   ", null)]
    [InlineData(null, null)]
    [InlineData("xx", null)]
    [InlineData("pt-BR", null)]
    [InlineData("en", "en")]
    [InlineData("fr", "fr")]
    [InlineData("FR", "fr")]
    [InlineData("ru-RU", "ru")]
    [InlineData("uk_UA", "uk")]
    [InlineData(" he ", "he")]
    [InlineData("de-AT", "de")]
    public void Resolve_NamesASupportedLanguageOrTheSystem(string? setting, string? expected) {
        LanguageList.Resolve(setting).Should().Be(expected);
    }

    [Theory]
    [InlineData("en", "English")]
    [InlineData("ru", "Русский")]
    [InlineData("uk", "Українська")]
    [InlineData("fr", "Français")]
    [InlineData("he", "עברית")]
    [InlineData("de", "Deutsch")]
    public Task NativeName_IsTheLanguagesOwnName(string code, string expected) => Gui.Run(() => {
        LanguageList.NativeName(code).Should().Be(expected);
    });

    [Fact]
    public Task NativeName_OfALanguageWxWidgetsDoesNotKnow_IsItsCode() => Gui.Run(() => {
        LanguageList.NativeName("qq").Should().Be("qq");
    });
}
