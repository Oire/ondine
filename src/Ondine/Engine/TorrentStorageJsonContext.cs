using System.Text.Json.Serialization;

namespace Oire.Ondine.Engine;

/// <summary>
/// The source-generated serializer for <c>torrents.json</c>: camelCase names, indented, enums written as
/// their names. Unknown properties are ignored and missing ones keep their defaults.
/// </summary>
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    WriteIndented = true,
    UseStringEnumConverter = true
)]
[JsonSerializable(typeof(StoredTorrentList))]
internal sealed partial class TorrentStorageJsonContext: JsonSerializerContext;
