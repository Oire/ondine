using System.Text.RegularExpressions;
using AwesomeAssertions;
using Oire.Ondine.Utils;

namespace Oire.Ondine.Tests.Localization;

/// <summary>
/// Checks every <c>Ondine.po</c> on disk as text, after SIC!'s (https://github.com/Oire/sic,
/// <c>tests/Sic.Tests/TranslationCatalogTests.cs</c>). Accelerators and shortcuts are the build's to check:
/// wxKit's WXKIT1001-1005 warnings are errors here. <see cref="CatalogLoadingTests"/> checks that the
/// embedded catalogs load.
/// </summary>
public sealed partial class TranslationCatalogTests {
    public static TheoryData<string> Languages => [.. LanguageList.TranslatedCodes];

    [Fact]
    public void EverySupportedLanguage_HasACatalog_AndNoOtherCatalogExists() {
        PoCatalog.Languages.Should().BeEquivalentTo(LanguageList.TranslatedCodes);
    }

    [Fact]
    public void Template_HasTheStrings() {
        var template = PoCatalog.LoadFile(PoCatalog.TemplatePath);

        template.Entries.Should().NotBeEmpty();
        template.Find("Unknown error").Should().NotBeNull("the engine's strings are extracted too");
    }

    [Theory]
    [MemberData(nameof(Languages))]
    public void Catalog_HasEveryStringOfTheTemplate(string language) {
        var template = PoCatalog.LoadFile(PoCatalog.TemplatePath);
        var catalog = PoCatalog.Load(language);

        template.Entries.Select(Key).Should().BeSubsetOf(
            catalog.Entries.Select(Key),
            "dotnet build -t:WxKitUpdateCatalogs brings every catalog up to date with the template"
        );
    }

    [Theory]
    [MemberData(nameof(Languages))]
    public void Catalog_HasNoFuzzyEntries(string language) {
        var catalog = PoCatalog.Load(language);

        catalog.Entries.Should().NotBeEmpty();
        catalog.Entries.Where(entry => entry.IsFuzzy).Should().BeEmpty();
    }

    [Theory]
    [MemberData(nameof(Languages))]
    public void Catalog_HasNoFuzzyHeader(string language) {
        PoCatalog.Load(language).IsHeaderFuzzy.Should().BeFalse("msgfmt drops a fuzzy header, and its Plural-Forms with it");
    }

    [Theory]
    [MemberData(nameof(Languages))]
    public void Catalog_DeclaresPluralForms(string language) {
        PoCatalog.Load(language).PluralFormCount.Should().HaveValue().And.BeGreaterThan(0);
    }

    [Theory(Skip = "Until Task 18, which translates the catalogs")]
    [MemberData(nameof(Languages))]
    public void Catalog_HasNoEmptyTranslations(string language) {
        PoCatalog.Load(language).Entries.Where(entry => !entry.IsTranslated).Should().BeEmpty();
    }

    [Theory]
    [MemberData(nameof(Languages))]
    public void Catalog_GivesEveryTranslatedPluralEntryOneFormPerPluralRule(string language) {
        var catalog = PoCatalog.Load(language);

        catalog.Entries
            .Where(entry => entry.IsPlural && entry.IsTranslated && entry.MsgStrs.Count != catalog.PluralFormCount)
            .Should().BeEmpty();
    }

    [Theory]
    [MemberData(nameof(Languages))]
    public void SingularEntries_KeepThePlaceholdersOfTheSourceText(string language) {
        var catalog = PoCatalog.Load(language);

        var mismatches = catalog.Entries
            .Where(entry => !entry.IsPlural && entry.IsTranslated)
            .Where(entry => !Placeholders(entry.MsgStrs[0]).SetEquals(Placeholders(entry.MsgId)))
            .Select(entry => $"{entry} -> \"{entry.MsgStrs[0]}\"");

        mismatches.Should().BeEmpty();
    }

    /// <summary>
    /// Every form after the first covers counts that need the number, such as 2 to 4 and 22 to 24 in Russian
    /// and Ukrainian, so each keeps every placeholder of the English plural.
    /// </summary>
    [Theory]
    [MemberData(nameof(Languages))]
    public void PluralEntries_KeepEveryPlaceholderInEveryFormAfterTheFirst(string language) {
        var catalog = PoCatalog.Load(language);

        var mismatches = catalog.Entries
            .Where(entry => entry.IsPlural && entry.IsTranslated)
            .SelectMany(entry => entry.MsgStrs
                .Skip(1)
                .Where(text => !Placeholders(text).SetEquals(Placeholders(entry.MsgIdPlural!)))
                .Select(text => $"{entry} -> \"{text}\""));

        mismatches.Should().BeEmpty();
    }

    /// <summary>
    /// The first form may drop a placeholder only when the English singular has none, as in "One file". With
    /// more than two forms it never may: there it also covers 21, 31 and so on.
    /// </summary>
    [Theory]
    [MemberData(nameof(Languages))]
    public void PluralEntries_KeepThePlaceholdersInTheFirstForm(string language) {
        var catalog = PoCatalog.Load(language);

        var mismatches = catalog.Entries
            .Where(entry => entry.IsPlural && entry.IsTranslated)
            .Where(entry => {
                var required = catalog.PluralFormCount > 2
                    ? Placeholders(entry.MsgIdPlural!)
                    : Placeholders(entry.MsgId);
                return !required.IsSubsetOf(Placeholders(entry.MsgStrs[0]));
            })
            .Select(entry => $"{entry} -> \"{entry.MsgStrs[0]}\"");

        mismatches.Should().BeEmpty();
    }

    /// <summary>An entry's identity: its context and its English text.</summary>
    private static string Key(PoEntry entry) => $"{entry.Context}\u0004{entry.MsgId}";

    /// <summary>The distinct <c>{0}</c>-style placeholders in a string, ignoring escaped braces.</summary>
    private static HashSet<string> Placeholders(string text) =>
        [.. PlaceholderPattern()
            .Matches(text.Replace("{{", String.Empty, StringComparison.Ordinal)
                .Replace("}}", String.Empty, StringComparison.Ordinal))
            .Select(match => match.Value)];

    [GeneratedRegex(@"\{\d+(?:,-?\d+)?(?::[^{}]*)?\}")]
    private static partial Regex PlaceholderPattern();
}
