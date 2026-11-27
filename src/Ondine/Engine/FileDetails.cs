namespace Oire.Ondine.Engine;

/// <summary>One file of a torrent and how much of it is downloaded.</summary>
/// <param name="Path">
/// The full path inside the torrent (<c>Season 1\Extras\Interview.mkv</c>), so files in nested folders keep
/// their place.
/// </param>
/// <param name="Size">The size in bytes.</param>
/// <param name="Progress">How much of it is downloaded, from 0 to 1.</param>
/// <param name="IsSkipped">Whether the user chose not to download it.</param>
internal sealed record FileDetails(string Path, long Size, double Progress, bool IsSkipped = false);
