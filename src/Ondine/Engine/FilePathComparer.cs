using System.Globalization;

namespace Oire.Ondine.Engine;

/// <summary>
/// Orders paths inside a torrent folder by folder: one name at a time, in the current culture and ignoring case,
/// so each folder's files sit together and a folder's name never sorts among another folder's files.
/// </summary>
internal sealed class FilePathComparer: IComparer<string> {
    private static readonly char[] Separators = [System.IO.Path.DirectorySeparatorChar, System.IO.Path.AltDirectorySeparatorChar];

    public static FilePathComparer Instance { get; } = new();

    public int Compare(string? x, string? y) {
        if (ReferenceEquals(x, y)) {
            return 0;
        }

        if (x is null) {
            return -1;
        }

        if (y is null) {
            return 1;
        }

        var left = x.Split(Separators);
        var right = y.Split(Separators);
        var culture = CultureInfo.CurrentCulture.CompareInfo;

        for (var index = 0; index < Math.Min(left.Length, right.Length); index++) {
            var order = culture.Compare(left[index], right[index], CompareOptions.IgnoreCase);
            if (order != 0) {
                return order;
            }
        }

        // A path that's another's start comes first; paths equal but for case or separators keep a fixed order.
        var byLength = left.Length.CompareTo(right.Length);
        return byLength != 0 ? byLength : String.CompareOrdinal(x, y);
    }
}
