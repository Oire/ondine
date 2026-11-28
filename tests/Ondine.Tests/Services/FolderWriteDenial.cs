using System.Security.AccessControl;
using System.Security.Principal;

namespace Oire.Ondine.Tests.Services;

/// <summary>
/// Makes a folder read-only for the current user until disposed. The read-only attribute doesn't stop Windows
/// from creating files in a folder, so this denies it in the folder's access list instead.
/// </summary>
internal sealed class FolderWriteDenial: IDisposable {
    private readonly DirectoryInfo _directory;
    private readonly FileSystemAccessRule _rule;

    private FolderWriteDenial(DirectoryInfo directory, FileSystemAccessRule rule) {
        _directory = directory;
        _rule = rule;
    }

    /// <summary>Denies creating files and folders in <paramref name="folder"/>.</summary>
    public static FolderWriteDenial Apply(string folder) {
        var directory = new DirectoryInfo(folder);
        var rule = new FileSystemAccessRule(
            WindowsIdentity.GetCurrent().User!,
            FileSystemRights.CreateFiles | FileSystemRights.CreateDirectories,
            InheritanceFlags.None,
            PropagationFlags.None,
            AccessControlType.Deny
        );
        var security = directory.GetAccessControl();
        security.AddAccessRule(rule);
        directory.SetAccessControl(security);
        return new FolderWriteDenial(directory, rule);
    }

    public void Dispose() {
        var security = _directory.GetAccessControl();
        security.RemoveAccessRule(_rule);
        _directory.SetAccessControl(security);
    }
}
