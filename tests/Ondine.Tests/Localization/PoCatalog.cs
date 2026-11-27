using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using App = Oire.Ondine.Utils.Constants.App;

namespace Oire.Ondine.Tests.Localization;

/// <summary>
/// A small reader for Ondine's gettext catalogs, enough to check them, adapted from SIC!'s
/// (https://github.com/Oire/sic, <c>tests/Sic.Tests/PoCatalog.cs</c>): multi-line strings, contexts and plural
/// entries are handled, the header is read for its flags and <c>nplurals</c> and then skipped, and obsolete
/// <c>#~</c> entries are skipped. A blank line ends an entry, as msginit and msgmerge write them.
/// </summary>
internal sealed partial class PoCatalog {
    private static readonly Lazy<string> RepositoryRootValue = new(FindRepositoryRoot);

    private PoCatalog(int? pluralFormCount, bool isHeaderFuzzy, IReadOnlyList<PoEntry> entries) {
        PluralFormCount = pluralFormCount;
        IsHeaderFuzzy = isHeaderFuzzy;
        Entries = entries;
    }

    /// <summary>The folder holding <c>Ondine.slnx</c>, found by walking up from the test assembly.</summary>
    public static string RepositoryRoot => RepositoryRootValue.Value;

    /// <summary>The app project's folder.</summary>
    public static string ProjectFolder => Path.Combine(RepositoryRoot, "src", "Ondine");

    /// <summary>The folder holding the template and one subfolder per language.</summary>
    public static string LocaleFolder => Path.Combine(ProjectFolder, "locale");

    /// <summary>The template the catalogs are made from.</summary>
    public static string TemplatePath => Path.Combine(LocaleFolder, $"{App.Name}.pot");

    /// <summary>Every language with an <c>Ondine.po</c> on disk, in ordinal order.</summary>
    public static IReadOnlyList<string> Languages =>
        [.. Directory.EnumerateDirectories(LocaleFolder)
            .Where(folder => File.Exists(Path.Combine(folder, $"{App.Name}.po")))
            .Select(folder => Path.GetFileName(folder))
            .Order(StringComparer.Ordinal)];

    /// <summary>
    /// The <c>nplurals</c> value from the header's <c>Plural-Forms</c>, or null when the header is missing or
    /// declares none.
    /// </summary>
    public int? PluralFormCount { get; }

    /// <summary>
    /// Whether the header carries <c>#, fuzzy</c>. msgfmt drops a fuzzy header, and its <c>Plural-Forms</c>
    /// with it.
    /// </summary>
    public bool IsHeaderFuzzy { get; }

    /// <summary>Every live entry, without the header and without obsolete entries.</summary>
    public IReadOnlyList<PoEntry> Entries { get; }

    /// <summary>The catalog of <paramref name="language"/>.</summary>
    public static PoCatalog Load(string language) =>
        LoadFile(Path.Combine(LocaleFolder, language, $"{App.Name}.po"));

    /// <summary>The catalog or template at <paramref name="path"/>.</summary>
    public static PoCatalog LoadFile(string path) {
        var lines = File.ReadAllLines(path, Encoding.UTF8);
        var entries = new List<PoEntry>();
        string? header = null;
        var isHeaderFuzzy = false;
        var builder = new PoEntryBuilder();

        void Flush() {
            if (builder.HasMsgId && !builder.IsObsolete) {
                if (builder.IsHeader) {
                    header = builder.HeaderText;
                    isHeaderFuzzy = builder.IsFuzzy;
                } else {
                    entries.Add(builder.Build());
                }
            }

            builder = new PoEntryBuilder();
        }

        for (var index = 0; index < lines.Length; index++) {
            var line = lines[index].Trim();

            if (line.Length == 0) {
                Flush();
                continue;
            }

            if (line.StartsWith('#')) {
                // A comment after a translation starts the next entry, even with no blank line between.
                if (builder.HasTranslation) {
                    Flush();
                }

                if (line.StartsWith("#~", StringComparison.Ordinal)) {
                    builder.IsObsolete = true;
                } else if (line.StartsWith("#,", StringComparison.Ordinal)) {
                    builder.IsFuzzy |= line[2..].Split(',').Any(flag => flag.Trim() == "fuzzy");
                }

                continue;
            }

            if (line.StartsWith('"')) {
                builder.Append(Unquote(line, path, index));
                continue;
            }

            var keyword = KeywordPattern().Match(line);
            if (!keyword.Success) {
                throw new FormatException($"{path}:{index + 1}: cannot read \"{line}\".");
            }

            var name = keyword.Groups["name"].Value;
            if (name is "msgid" or "msgctxt" && builder.HasTranslation) {
                Flush();
            }

            var form = keyword.Groups["form"].Success
                ? Int32.Parse(keyword.Groups["form"].Value, CultureInfo.InvariantCulture)
                : (int?)null;
            builder.Start(name, form, index + 1);
            builder.Append(Unquote(line[keyword.Length..].Trim(), path, index));
        }

        Flush();

        var plurals = header is null ? null : NPluralsPattern().Match(header);
        var pluralFormCount = plurals is { Success: true }
            ? Int32.Parse(plurals.Groups[1].Value, CultureInfo.InvariantCulture)
            : (int?)null;

        return new PoCatalog(pluralFormCount, isHeaderFuzzy, entries);
    }

    /// <summary>The entry for <paramref name="msgId"/> with no context, or null when the catalog lacks it.</summary>
    public PoEntry? Find(string msgId) =>
        Entries.FirstOrDefault(entry => entry.Context is null && entry.MsgId == msgId);

    private static string Unquote(string text, string path, int index) {
        if (text.Length < 2 || text[0] != '"' || text[^1] != '"') {
            throw new FormatException($"{path}:{index + 1}: expected a quoted string, got \"{text}\".");
        }

        var result = new StringBuilder(text.Length);
        for (var position = 1; position < text.Length - 1; position++) {
            var character = text[position];
            if (character != '\\' || position == text.Length - 2) {
                result.Append(character);
                continue;
            }

            position++;
            result.Append(text[position] switch {
                'n' => '\n',
                'r' => '\r',
                't' => '\t',
                var other => other,
            });
        }

        return result.ToString();
    }

    private static string FindRepositoryRoot() {
        for (var folder = new DirectoryInfo(AppContext.BaseDirectory); folder is not null; folder = folder.Parent) {
            if (File.Exists(Path.Combine(folder.FullName, "Ondine.slnx"))) {
                return folder.FullName;
            }
        }

        throw new DirectoryNotFoundException($"No Ondine.slnx above {AppContext.BaseDirectory}.");
    }

    [GeneratedRegex(@"^(?<name>msgctxt|msgid_plural|msgid|msgstr)(?:\[(?<form>\d+)\])?")]
    private static partial Regex KeywordPattern();

    [GeneratedRegex(@"nplurals\s*=\s*(\d+)")]
    private static partial Regex NPluralsPattern();
}
