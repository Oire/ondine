using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace Oire.Ondine.Services;

/// <summary>
/// Turns an appcast's release notes, Markdown (what <c>changelogs/&lt;version&gt;.md</c> holds, and what the release
/// script embeds) or HTML, into plain text for the Update available dialog's read-only field, which a screen reader
/// reads line by line: no markup characters, headings and list items on lines of their own, links as their text.
/// </summary>
internal static partial class ReleaseNotesFormatter {
    /// <summary>The notes as plain text, with <c>\n</c> between lines; empty when there are none.</summary>
    public static string ToPlainText(string? notes) {
        if (String.IsNullOrWhiteSpace(notes)) {
            return String.Empty;
        }

        var text = notes.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');
        text = KnownHtmlTag().IsMatch(text) ? FromHtml(text) : FromMarkdown(text);
        return Tidy(text);
    }

    private static string FromHtml(string html) {
        var text = ScriptOrStyle().Replace(html, String.Empty);

        // Line breaks in HTML source are spaces; the tags decide where lines go.
        text = text.Replace('\n', ' ');
        text = LineBreak().Replace(text, "\n");
        text = ListItem().Replace(text, "\n- ");
        text = BlockTag().Replace(text, "\n");
        text = HtmlTag().Replace(text, String.Empty);
        text = WebUtility.HtmlDecode(text);
        return Spaces().Replace(text, " ");
    }

    private static string FromMarkdown(string markdown) {
        var result = new StringBuilder();
        foreach (var raw in markdown.Split('\n')) {
            var line = raw.TrimEnd();

            // Code fences and rules carry no words.
            if (CodeFence().IsMatch(line) || Rule().IsMatch(line)) {
                result.Append('\n');
                continue;
            }

            line = Heading().Replace(line, "$1");
            line = Quote().Replace(line, String.Empty);
            line = Bullet().Replace(line, "$1- ");
            line = Image().Replace(line, "$1");
            line = Link().Replace(line, "$1");
            line = AutoLink().Replace(line, "$1");
            line = Strong().Replace(line, "$2");
            line = Struck().Replace(line, "$1");
            line = StarEmphasis().Replace(line, "$1");
            line = UnderscoreEmphasis().Replace(line, "$1");
            line = Code().Replace(line, "$1");
            line = Escaped().Replace(line, "$1");
            result.Append(line).Append('\n');
        }

        return result.ToString();
    }

    /// <summary>Trims the end of each line, keeps at most one empty line in a row, and trims the whole.</summary>
    private static string Tidy(string text) {
        var result = new StringBuilder();
        var blank = 0;
        foreach (var raw in text.Split('\n')) {
            var line = raw.TrimEnd();
            if (line.Trim().Length == 0) {
                blank++;
                continue;
            }

            if (result.Length > 0) {
                result.Append(blank > 0 ? "\n\n" : "\n");
            }

            blank = 0;

            // A space left at the start by a tag that became a line break.
            result.Append(line.StartsWith(' ') && !line.StartsWith("  ", StringComparison.Ordinal) ? line[1..] : line);
        }

        return result.ToString();
    }

    /// <summary>A tag HTML release notes have; a Markdown autolink, <c>&lt;https://…&gt;</c>, isn't one.</summary>
    [GeneratedRegex(
        @"<\s*/?\s*(p|br|li|ul|ol|h[1-6]|div|a|b|i|em|strong|span|code|pre|table|tr|td|blockquote|img|hr)\b[^>]*>",
        RegexOptions.IgnoreCase)]
    private static partial Regex KnownHtmlTag();

    [GeneratedRegex(@"<\s*/?\s*[a-zA-Z][^>]*>")]
    private static partial Regex HtmlTag();

    [GeneratedRegex(@"<\s*(script|style)\b.*?<\s*/\s*\1\s*>", RegexOptions.IgnoreCase | RegexOptions.Singleline)]
    private static partial Regex ScriptOrStyle();

    [GeneratedRegex(@"<\s*br\s*/?\s*>", RegexOptions.IgnoreCase)]
    private static partial Regex LineBreak();

    [GeneratedRegex(@"<\s*li\b[^>]*>", RegexOptions.IgnoreCase)]
    private static partial Regex ListItem();

    [GeneratedRegex(@"<\s*/?\s*(p|div|h[1-6]|ul|ol|tr|table|blockquote|pre|section|article)\b[^>]*>",
        RegexOptions.IgnoreCase)]
    private static partial Regex BlockTag();

    [GeneratedRegex(@"[ \t ]{2,}")]
    private static partial Regex Spaces();

    [GeneratedRegex(@"^\s*(```|~~~)")]
    private static partial Regex CodeFence();

    [GeneratedRegex(@"^\s{0,3}([-*_])(\s*\1){2,}\s*$")]
    private static partial Regex Rule();

    [GeneratedRegex(@"^\s{0,3}#{1,6}\s+(.*?)(\s+#+)?\s*$")]
    private static partial Regex Heading();

    [GeneratedRegex(@"^\s{0,3}>\s?")]
    private static partial Regex Quote();

    [GeneratedRegex(@"^(\s*)[*+-]\s+")]
    private static partial Regex Bullet();

    [GeneratedRegex(@"!\[([^\]]*)\]\([^)]*\)")]
    private static partial Regex Image();

    [GeneratedRegex(@"\[([^\]]+)\]\([^)]*\)")]
    private static partial Regex Link();

    [GeneratedRegex(@"<((https?|mailto):[^>\s]+)>")]
    private static partial Regex AutoLink();

    [GeneratedRegex(@"(\*\*|__)(?=\S)(.+?)(?<=\S)\1")]
    private static partial Regex Strong();

    [GeneratedRegex(@"~~(?=\S)(.+?)(?<=\S)~~")]
    private static partial Regex Struck();

    [GeneratedRegex(@"(?<![\w*])\*(?=\S)(.+?)(?<=\S)\*(?![\w*])")]
    private static partial Regex StarEmphasis();

    [GeneratedRegex(@"(?<![\w_])_(?=\S)(.+?)(?<=\S)_(?![\w_])")]
    private static partial Regex UnderscoreEmphasis();

    [GeneratedRegex(@"`+([^`]+)`+")]
    private static partial Regex Code();

    [GeneratedRegex(@"\\([\\`*_{}\[\]()#+\-.!>])")]
    private static partial Regex Escaped();
}
