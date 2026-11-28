using Oire.Ondine.Engine;

namespace Oire.Ondine.Tests.Engine;

/// <summary>Free space that a test sets by hand; null means "can't be told".</summary>
internal sealed class FakeFreeSpaceSource: IFreeSpaceSource {
    public FakeFreeSpaceSource(long? bytesFree) => BytesFree = bytesFree;

    public long? BytesFree { get; set; }

    /// <summary>The folders asked about, in order.</summary>
    public List<string> Asked { get; } = [];

    public long? GetAvailableFreeSpace(string folder) {
        Asked.Add(folder);
        return BytesFree;
    }
}
