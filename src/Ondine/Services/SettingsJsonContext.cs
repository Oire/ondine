using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using Oire.Ondine.Services.Configuration;

namespace Oire.Ondine.Services;

/// <summary>
/// The source-generated serializer for <c>settings.json</c>: camelCase names, indented, enums written as their
/// names (<c>"kind": "Never"</c>). Unknown properties are ignored and missing ones keep their defaults, so later
/// versions can add settings. Comments and trailing commas are allowed, for a file edited by hand.
/// </summary>
/// <remarks>
/// Use <see cref="Readable"/>, not <c>Default</c>: it writes <c>+</c> and letters outside ASCII as they are, so
/// the file says <c>"Ctrl+Alt+Shift+O"</c> and a Cyrillic folder name reads as itself. The settings file is
/// never put into a web page, so the stricter escaping buys nothing.
/// </remarks>
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    WriteIndented = true,
    UseStringEnumConverter = true,
    ReadCommentHandling = JsonCommentHandling.Skip,
    AllowTrailingCommas = true
)]
[JsonSerializable(typeof(AppSettings))]
internal sealed partial class SettingsJsonContext: JsonSerializerContext {
    /// <summary>The generated options with an encoder that escapes only what JSON requires.</summary>
    /// <remarks>
    /// Made on first use rather than in a static initializer: <c>Default</c> is initialized in the generated
    /// part of this class, and the order of static initializers across the parts of a class isn't defined.
    /// </remarks>
    public static SettingsJsonContext Readable {
        get => field ??= new SettingsJsonContext(
            new JsonSerializerOptions(Default.Options) { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping }
        );
    }
}
