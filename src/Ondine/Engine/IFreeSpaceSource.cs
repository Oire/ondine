namespace Oire.Ondine.Engine;

/// <summary>Tells how much space is free on a folder's drive; tests use a fake.</summary>
internal interface IFreeSpaceSource {
    /// <summary>
    /// The bytes free for the current user on the drive that holds <paramref name="folder"/>, or null
    /// when that can't be told (a share Windows doesn't report on, a drive that went away).
    /// </summary>
    long? GetAvailableFreeSpace(string folder);
}
