using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;

namespace Oire.Ondine.Tests.Ui;

/// <summary>
/// Writes a shortcut with its AppUserModelID as Inno Setup 6 writes it for <c>[Icons]</c>: as a <c>VT_BSTR</c>, where
/// most programs write a <c>VT_LPWSTR</c>.
/// </summary>
internal static class InnoShortcut {
    /// <summary><c>CLSID_ShellLink</c> (<c>ShlGuid.h</c>).</summary>
    private static readonly Guid ShellLinkClass = new("00021401-0000-0000-C000-000000000046");

    /// <summary><c>PKEY_AppUserModel_ID</c> (<c>propkey.h</c>).</summary>
    private static readonly PropertyKey AppUserModelId = new(new Guid("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3"), 5);

    /// <summary>Makes the shortcut <paramref name="path"/> with <paramref name="appUserModelId"/> and no target.</summary>
    public static void Write(string path, string appUserModelId) {
        var link = Activator.CreateInstance(Type.GetTypeFromCLSID(ShellLinkClass, throwOnError: true)!)!;
        BstrVariant value = new() { Type = (ushort)VarEnum.VT_BSTR, Text = Marshal.StringToBSTR(appUserModelId) };
        try {
            var properties = (IPropertyStore)link;
            properties.SetValue(AppUserModelId, value);
            properties.Commit();
            ((IPersistFile)link).Save(path, fRemember: true);
        } finally {
            Marshal.FreeBSTR(value.Text);
            Marshal.FinalReleaseComObject(link);
        }
    }
}
