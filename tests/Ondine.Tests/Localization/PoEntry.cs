namespace Oire.Ondine.Tests.Localization;

/// <summary>One live entry of an <c>Ondine.po</c> catalog.</summary>
/// <param name="Context">The <c>msgctxt</c>, or null when the entry has none.</param>
/// <param name="MsgId">The English source text.</param>
/// <param name="MsgIdPlural">The English plural, or null for a singular entry.</param>
/// <param name="MsgStrs">The translations: one for a singular entry, one per plural form otherwise.</param>
/// <param name="IsFuzzy">Whether the entry carries a <c>#, fuzzy</c> flag.</param>
/// <param name="Line">The line its <c>msgid</c> is on, for failure messages.</param>
internal sealed record PoEntry(
    string? Context,
    string MsgId,
    string? MsgIdPlural,
    IReadOnlyList<string> MsgStrs,
    bool IsFuzzy,
    int Line
) {
    public bool IsPlural => MsgIdPlural is not null;

    /// <summary>Whether every translation is filled in.</summary>
    public bool IsTranslated => MsgStrs.Count > 0 && MsgStrs.All(text => text.Length > 0);

    public override string ToString() => $"line {Line}: \"{MsgId}\"";
}
