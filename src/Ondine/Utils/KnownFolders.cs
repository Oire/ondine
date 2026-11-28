using System.Runtime.InteropServices;
using Serilog;

namespace Oire.Ondine.Utils;

/// <summary>Windows' known folders that .NET's <see cref="Environment.SpecialFolder"/> doesn't list.</summary>
internal static class KnownFolders {
    private static readonly Guid FolderIdDownloads = new("374DE290-123F-4565-9164-39C4925E467B");

    /// <summary>
    /// The user's Downloads folder, wherever they moved it; <c>%USERPROFILE%\Downloads</c> when Windows can't
    /// say.
    /// </summary>
    public static string Downloads() {
        try {
            var result = SHGetKnownFolderPath(FolderIdDownloads, 0, IntPtr.Zero, out var pointer);

            try {
                if (result == 0 && Marshal.PtrToStringUni(pointer) is { Length: > 0 } path) {
                    return path;
                }

                Log.Warning("SHGetKnownFolderPath(Downloads) failed: 0x{Result:X8}", result);
            } finally {
                Marshal.FreeCoTaskMem(pointer);
            }
        } catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException) {
            Log.Warning(ex, "SHGetKnownFolderPath is not available");
        }

        return DownloadsUnder(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));
    }

    /// <summary>The Downloads folder in a user profile folder, for when Windows can't say where it is.</summary>
    internal static string DownloadsUnder(string userProfile) => Path.Combine(userProfile, "Downloads");

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int SHGetKnownFolderPath(
        [MarshalAs(UnmanagedType.LPStruct)] Guid folderId,
        uint flags,
        IntPtr token,
        out IntPtr path
    );
}
