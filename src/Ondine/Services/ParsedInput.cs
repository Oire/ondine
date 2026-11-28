namespace Oire.Ondine.Services;

/// <summary>What <see cref="InputParser"/> found in command-line arguments, clipboard text or a list of files.</summary>
/// <param name="Requests">The torrents to add, in the order they came.</param>
/// <param name="IgnoredCount">How many items were neither a magnet link nor a <c>.torrent</c> file.</param>
/// <param name="StartMinimized">Whether the arguments held <c>--minimized</c>.</param>
internal sealed record ParsedInput(IReadOnlyList<AddRequest> Requests, int IgnoredCount, bool StartMinimized) {
    /// <summary>Nothing at all, such as an empty clipboard.</summary>
    public static ParsedInput Empty { get; } = new([], 0, false);

    /// <summary>Whether there was anything to add or to report as ignored.</summary>
    public bool IsEmpty => Requests.Count == 0 && IgnoredCount == 0;
}
