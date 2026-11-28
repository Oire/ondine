using System.Security.AccessControl;
using System.Security.Principal;

namespace Oire.Ondine.Tests.Engine;

/// <summary>
/// Keeps the current user from reading a file, or even seeing it, until disposed: it denies reading the file and its
/// attributes, and listing its folder, so <see cref="File.Exists"/> says false although the file is there.
/// </summary>
internal sealed class FileReadDenial: IDisposable {
    private readonly FileInfo _file;
    private readonly FileSystemAccessRule _fileRule;
    private readonly DirectoryInfo _folder;
    private readonly FileSystemAccessRule _folderRule;

    private FileReadDenial(FileInfo file, FileSystemAccessRule fileRule, DirectoryInfo folder,
        FileSystemAccessRule folderRule) {
        _file = file;
        _fileRule = fileRule;
        _folder = folder;
        _folderRule = folderRule;
    }

    /// <summary>Denies reading <paramref name="path"/> and listing the folder it's in.</summary>
    public static FileReadDenial Apply(string path) {
        var user = WindowsIdentity.GetCurrent().User!;
        var file = new FileInfo(path);
        var fileRule = new FileSystemAccessRule(user, FileSystemRights.ReadData | FileSystemRights.ReadAttributes,
            AccessControlType.Deny);
        var fileSecurity = file.GetAccessControl();
        fileSecurity.AddAccessRule(fileRule);
        file.SetAccessControl(fileSecurity);

        var folder = file.Directory!;
        var folderRule = new FileSystemAccessRule(user, FileSystemRights.ListDirectory, InheritanceFlags.None,
            PropagationFlags.None, AccessControlType.Deny);
        var folderSecurity = folder.GetAccessControl();
        folderSecurity.AddAccessRule(folderRule);
        folder.SetAccessControl(folderSecurity);
        return new FileReadDenial(file, fileRule, folder, folderRule);
    }

    public void Dispose() {
        var folderSecurity = _folder.GetAccessControl();
        folderSecurity.RemoveAccessRule(_folderRule);
        _folder.SetAccessControl(folderSecurity);

        var fileSecurity = _file.GetAccessControl();
        fileSecurity.RemoveAccessRule(_fileRule);
        _file.SetAccessControl(fileSecurity);
    }
}
