namespace Oire.Ondine.Services;

/// <summary>What a copy of Ondine started later was started with, as <see cref="InputParser"/> read it.</summary>
internal sealed class ArgumentsReceivedEventArgs(ParsedInput input): EventArgs {
    public ParsedInput Input { get; } = input;

    /// <summary>The torrents to add.</summary>
    public IReadOnlyList<AddRequest> Requests => Input.Requests;

    /// <summary>How many of the arguments were neither a magnet link nor a <c>.torrent</c> file.</summary>
    public int IgnoredCount => Input.IgnoredCount;
}
