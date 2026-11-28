namespace Oire.Ondine.Engine;

/// <summary>The result of adding one magnet link or torrent file.</summary>
internal sealed record AddResult {
    public required AddOutcome Outcome { get; init; }

    /// <summary>The torrent's Id when it was added or already present.</summary>
    public string? Id { get; init; }

    /// <summary>The torrent's name, when it's known.</summary>
    public string? Name { get; init; }

    /// <summary>Why it was refused, in plain words, for <see cref="AddOutcome.Invalid"/> and
    /// <see cref="AddOutcome.NotEnoughSpace"/>.</summary>
    public string? Reason { get; init; }

    /// <summary>For <see cref="AddOutcome.NotEnoughSpace"/>, the bytes still to download.</summary>
    public long BytesNeeded { get; init; }

    /// <summary>For <see cref="AddOutcome.NotEnoughSpace"/>, the bytes free for this torrent on its drive.</summary>
    public long BytesFree { get; init; }

    /// <summary>For <see cref="AddOutcome.NotEnoughSpace"/>, the drive, such as <c>D:</c>.</summary>
    public string? Drive { get; init; }

    public static AddResult Added(string id, string name) => new() { Outcome = AddOutcome.Added, Id = id, Name = name };

    public static AddResult AlreadyPresent(string id, string name) =>
        new() { Outcome = AddOutcome.AlreadyPresent, Id = id, Name = name };

    public static AddResult Invalid(string reason) => new() { Outcome = AddOutcome.Invalid, Reason = reason };

    public static AddResult NotEnoughSpace(string name, DiskSpaceShortage shortage) => new() {
        Outcome = AddOutcome.NotEnoughSpace,
        Name = name,
        Reason = shortage.Describe(),
        BytesNeeded = shortage.BytesNeeded,
        BytesFree = shortage.BytesFree,
        Drive = shortage.Drive,
    };
}
