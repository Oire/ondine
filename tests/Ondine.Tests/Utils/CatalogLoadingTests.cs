using System.Globalization;
using AwesomeAssertions;
using Oire.Ondine.Services.Configuration;
using Oire.Ondine.Tests.Localization;
using Oire.Ondine.Utils;
using WxKit;
using App = Oire.Ondine.Utils.Constants.App;

namespace Oire.Ondine.Tests.Utils;

/// <summary>
/// The catalogs the build embeds in <c>ondine.dll</c> load, and <see cref="InterfaceLanguage.Apply"/> sets the
/// direction and the cultures with them.
/// </summary>
public class CatalogLoadingTests {
    public static TheoryData<string> TranslatedLanguages => [.. LanguageList.TranslatedCodes];

    [Fact]
    public void EveryTranslatedLanguage_IsEmbeddedInTheApp() {
        var resources = typeof(InterfaceLanguage).Assembly.GetManifestResourceNames();

        foreach (var language in LanguageList.TranslatedCodes) {
            resources.Should().Contain($"locale/{language}/{App.Name}.mo");

            // wxWidgets isn't translated into Hebrew, so its own text (stock button labels) stays English there.
            if (language != "he") {
                resources.Should().Contain($"locale/{language}/wxstd.mo", "wxWidgets' own text follows the language too");
            }
        }
    }

    [Theory]
    [MemberData(nameof(TranslatedLanguages))]
    public Task Apply_LoadsTheCatalog_AndSetsTheCulture(string language) => Gui.Run(() => {
        using var scope = new InterfaceLanguageScope();

        var applied = InterfaceLanguage.Apply(language);

        applied.Should().Be(language);
        InterfaceLanguage.Current.Should().Be(language, "Help, then User manual opens that language's manual");
        Translations.Current.Should().NotBeNull();
        Translations.Current!.IsLoaded(App.Name).Should().BeTrue();
        Translations.Current.GetBestTranslation(App.Name).Should().Be(language);
        CultureInfo.CurrentCulture.Name.Should().Be(language);
        CultureInfo.CurrentUICulture.Name.Should().Be(language);
        CultureInfo.DefaultThreadCurrentCulture!.Name.Should().Be(language);
        CultureInfo.DefaultThreadCurrentUICulture!.Name.Should().Be(language);
    });

    [Theory]
    [MemberData(nameof(TranslatedLanguages))]
    public Task Apply_TranslatesAKnownString(string language) => Gui.Run(() => {
        using var scope = new InterfaceLanguageScope();

        InterfaceLanguage.Apply(language);

        Gettext._("Unknown error").Should().NotBe("Unknown error");
        Gettext._("&Open torrent file...\tCtrl+O").Should().NotBe("&Open torrent file...\tCtrl+O")
            .And.EndWith("\tCtrl+O", "the shortcut stays as it is");
    });

    [Fact]
    public Task Apply_German_TranslatesTheMenus() => Gui.Run(() => {
        using var scope = new InterfaceLanguageScope();

        InterfaceLanguage.Apply("de");

        Gettext._("&File").Should().Be("&Datei");
        Gettext._("&Open torrent file...\tCtrl+O").Should().Be("Torrent-Datei &öffnen...\tCtrl+O");
        Gettext._("Paused").Should().Be("Pausiert");
    });

    [Theory]
    [InlineData(1, "1 торрент")]
    [InlineData(3, "3 торрента")]
    [InlineData(5, "5 торрентов")]
    [InlineData(11, "11 торрентов")]
    [InlineData(21, "21 торрент")]
    [InlineData(22, "22 торрента")]
    public Task Apply_Russian_UsesItsThreePluralForms(int count, string expected) => Gui.Run(() => {
        using var scope = new InterfaceLanguageScope();

        InterfaceLanguage.Apply("ru");

        Gettext._n("{0} torrent", "{0} torrents", count, count).Should().Be(expected);
    });

    [Fact]
    public Task Apply_German_FormatsNumbersInGerman() => Gui.Run(() => {
        using var scope = new InterfaceLanguageScope();

        InterfaceLanguage.Apply("de");

        1.5.ToString(CultureInfo.CurrentCulture).Should().Be("1,5");
    });

    [Fact]
    public Task Apply_Hebrew_ThenEnglish_FlipsTheLayoutDirectionAndBack() => Gui.Run(() => {
        using var scope = new InterfaceLanguageScope();

        InterfaceLanguage.Apply("he");
        Application.LayoutDirection.Should().Be(LayoutDirection.RightToLeft);

        InterfaceLanguage.Apply("en");
        Application.LayoutDirection.Should().Be(LayoutDirection.LeftToRight);
        CultureInfo.CurrentCulture.Name.Should().Be("en");
    });

    [Fact]
    public Task Apply_Hebrew_LaysOutNewWindowsRightToLeft() => Gui.Run(async () => {
        using var scope = new InterfaceLanguageScope();

        InterfaceLanguage.Apply("he");
        var frame = new Frame(null, "Test frame");

        try {
            frame.LayoutDirection.Should().Be(LayoutDirection.RightToLeft);
        } finally {
            frame.Destroy();
        }

        await Gui.WaitUntil(() => frame.IsDestroyed);
    });

    [Fact]
    public Task Apply_English_LeavesTheStringsAsTheyAre() => Gui.Run(() => {
        using var scope = new InterfaceLanguageScope();

        InterfaceLanguage.Apply("fr");
        InterfaceLanguage.Apply("en").Should().Be(LanguageList.English);
        InterfaceLanguage.Current.Should().Be(LanguageList.English);

        Gettext._("Unknown error").Should().Be("Unknown error");
    });

    [Theory]
    [InlineData("System")]
    [InlineData("")]
    [InlineData("xx")]
    public Task Apply_TheSystemLanguage_UsesWindowsCultures(string setting) => Gui.Run(() => {
        using var scope = new InterfaceLanguageScope();

        var applied = InterfaceLanguage.Apply(setting);

        LanguageList.SupportedCodes.Should().Contain(applied);
        InterfaceLanguage.Current.Should().Be(applied, "the manual's language is the one applied, never \"System\"");
        CultureInfo.CurrentCulture.Should().Be(InterfaceLanguage.SystemCulture());
        CultureInfo.CurrentUICulture.Should().Be(InterfaceLanguage.SystemUICulture());
        Application.LayoutDirection.Should().Be(
            applied == "he" ? LayoutDirection.RightToLeft : LayoutDirection.LeftToRight
        );
    });

    /// <summary>
    /// The language the user prefers first wins when Ondine ships it, English included, which has no catalog:
    /// with English first and a translated language after it, the interface is English and so is the layout.
    /// </summary>
    [Fact]
    public Task Apply_TheSystemLanguage_IsTheFirstPreferredLanguageOndineShips() => Gui.Run(() => {
        using var scope = new InterfaceLanguageScope();
        var expected = UILocale.PreferredLanguages
            .Select(LanguageList.Resolve)
            .FirstOrDefault(code => code is not null) ?? LanguageList.English;

        var applied = InterfaceLanguage.Apply(GeneralSettings.SystemLanguage);

        applied.Should().Be(expected, $"Windows prefers {String.Join(", ", UILocale.PreferredLanguages)}");
        Translations.Current!.IsLoaded(App.Name).Should().Be(expected != LanguageList.English);
    });

    [Fact]
    public Task Apply_AgainWithAnotherLanguage_ReplacesTheCatalogs() => Gui.Run(() => {
        using var scope = new InterfaceLanguageScope();

        InterfaceLanguage.Apply("fr");
        InterfaceLanguage.Apply("ru");

        Translations.Current!.GetBestTranslation(App.Name).Should().Be("ru");
        Translations.Current.IsLoaded(App.Name).Should().BeTrue();
        CultureInfo.CurrentCulture.Name.Should().Be("ru");
    });
}
