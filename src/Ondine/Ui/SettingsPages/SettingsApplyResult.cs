namespace Oire.Ondine.Ui.SettingsPages;

/// <summary>What came of putting new settings in force.</summary>
/// <param name="Saved">Whether they were written to <c>settings.json</c>; they're in force either way.</param>
/// <param name="LanguageChanged">
/// Whether the interface language changed, which takes a new main window once the Settings dialog has closed.
/// </param>
/// <param name="Problems">What couldn't be applied, one plain sentence each; empty when everything was.</param>
internal sealed record SettingsApplyResult(bool Saved, bool LanguageChanged, IReadOnlyList<string> Problems);
