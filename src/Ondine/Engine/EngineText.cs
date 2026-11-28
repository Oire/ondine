using System.Diagnostics.CodeAnalysis;
using System.Globalization;

namespace Oire.Ondine.Engine;

/// <summary>
/// Translates the few strings <c>Engine/</c> writes for the user (add refusals, error texts, the sizes
/// in them) without <c>Engine/</c> referencing wxKit. <c>Program</c> hands it wxKit's gettext lookup at
/// startup; until then, and in tests, the strings stay in English.
/// </summary>
/// <remarks>
/// The shortcut is named <c>_</c>, as gettext's own is, so wxKit's string extractor finds the calls and
/// the strings reach the catalogs. Lookups may run on any thread, as wxKit's do.
/// </remarks>
[SuppressMessage(
    "Naming",
    "CA1707:Identifiers should not contain underscores",
    Justification = "gettext's name, which the extractor knows."
)]
internal static class EngineText {
    /// <summary>The unit sizes and speeds are counted in: 1024 bytes, as Windows Explorer counts them.</summary>
    public const long Kilobyte = 1024;

    private static readonly Func<string, string> English = static text => text;
    private static volatile Func<string, string> _translator = English;

    /// <summary>Uses <paramref name="translator"/> for every later lookup.</summary>
    public static void UseTranslator(Func<string, string> translator) =>
        _translator = translator ?? throw new ArgumentNullException(nameof(translator));

    /// <summary>Goes back to English, for tests.</summary>
    internal static void ResetTranslator() => _translator = English;

    /// <summary>The translation of <paramref name="text"/>.</summary>
    public static string _(string text) => _translator(text);

    /// <summary>
    /// The translation of <paramref name="text"/>, formatted with <paramref name="args"/> in the current
    /// culture.
    /// </summary>
    public static string _(string text, params object?[] args) =>
        String.Format(CultureInfo.CurrentCulture, _translator(text), args);

    /// <summary>
    /// A size in 1024-based units, written as Windows Explorer writes them (bytes, KB, MB, GB, TB), with
    /// up to three significant digits.
    /// </summary>
    public static string Size(long bytes) {
        if (bytes < Kilobyte) {
            return _("{0} bytes", Math.Max(bytes, 0));
        }

        double value = bytes;
        var unit = 0;

        while (value >= Kilobyte && unit < 4) {
            value /= Kilobyte;
            unit++;
        }

        var number = Number(value);

        return unit switch {
            1 => _("{0} KB", number),
            2 => _("{0} MB", number),
            3 => _("{0} GB", number),
            _ => _("{0} TB", number),
        };
    }

    /// <summary>
    /// A number of a unit with up to three significant digits, in the current culture: "512", "99.9", "1.5". Sizes
    /// and speeds are all written with it.
    /// </summary>
    public static string Number(double value) {
        var format = value >= 100 ? "0" : value >= 10 ? "0.#" : "0.##";
        return value.ToString(format, CultureInfo.CurrentCulture);
    }
}
