using System.Globalization;
using Oire.Ondine.Engine;
using Oire.Ondine.Utils;
using WxKit;

namespace Oire.Ondine.Tests.Localization;

/// <summary>
/// Puts back what <see cref="InterfaceLanguage.Apply"/> changes (the translations, <see cref="InterfaceLanguage.Current"/>,
/// the layout direction and the four cultures), and the engine's own text, when disposed, so a test that applies a
/// language leaves the next test in English.
/// Create and dispose it on the GUI thread.
/// </summary>
internal sealed class InterfaceLanguageScope: IDisposable {
    private readonly string _language = InterfaceLanguage.Current;
    private readonly LayoutDirection _direction = Application.LayoutDirection;
    private readonly CultureInfo _culture = CultureInfo.CurrentCulture;
    private readonly CultureInfo _uiCulture = CultureInfo.CurrentUICulture;
    private readonly CultureInfo? _defaultCulture = CultureInfo.DefaultThreadCurrentCulture;
    private readonly CultureInfo? _defaultUICulture = CultureInfo.DefaultThreadCurrentUICulture;

    public void Dispose() {
        // The test program never sets translations up, so none is what it started with.
        Translations.Current = null;
        EngineText.ResetTranslator();
        InterfaceLanguage.Current = _language;
        Application.LayoutDirection = _direction;
        CultureInfo.CurrentCulture = _culture;
        CultureInfo.CurrentUICulture = _uiCulture;
        CultureInfo.DefaultThreadCurrentCulture = _defaultCulture;
        CultureInfo.DefaultThreadCurrentUICulture = _defaultUICulture;
    }
}
