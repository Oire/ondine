using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace Oire.Ondine.Tests.Engine;

/// <summary>How a file sits on disk: whether it's sparse, and how much of the disk it really takes.</summary>
internal static class FileAllocation {
    private const int FileStandardInfo = 1;

    /// <summary>Whether the file system keeps <paramref name="path"/> as a sparse file.</summary>
    public static bool IsSparse(string path) => File.GetAttributes(path).HasFlag(FileAttributes.SparseFile);

    /// <summary>The bytes of disk allocated to <paramref name="path"/>, which for a sparse file is what was written.</summary>
    public static long AllocatedSize(string path) {
        using var handle = File.OpenHandle(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);

        // FILE_STANDARD_INFO: AllocationSize, EndOfFile, then the link count and two flags, 24 bytes in all.
        var info = new long[3];

        if (!GetFileInformationByHandleEx(handle, FileStandardInfo, info, (uint)(info.Length * sizeof(long)))) {
            throw new IOException($"The allocation of {path} couldn't be read.", Marshal.GetHRForLastWin32Error());
        }

        return info[0];
    }

    [DllImport("kernel32.dll", ExactSpelling = true, SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetFileInformationByHandleEx(
        SafeFileHandle file,
        int fileInformationClass,
        [Out] long[] information,
        uint bufferSize
    );
}
