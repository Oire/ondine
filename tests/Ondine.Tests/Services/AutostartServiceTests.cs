using System.Security.AccessControl;
using System.Security.Principal;
using AwesomeAssertions;
using Microsoft.Win32;
using Oire.Ondine.Services;

namespace Oire.Ondine.Tests.Services;

/// <summary>
/// <see cref="AutostartService"/> against a test key of its own under <c>HKEY_CURRENT_USER\Software</c>, never the
/// real Run key; the key is deleted after each test.
/// </summary>
public sealed class AutostartServiceTests: IDisposable {
    private const string ExePath = @"C:\Program Files\Oire\Ondine\Ondine.exe";
    private readonly string _keyPath = $@"Software\Ondine.Tests.Autostart.{Guid.NewGuid():N}";

    public void Dispose() {
        // A key that refuses writes can't be deleted either, so its deny rule goes first.
        using (var key = Registry.CurrentUser.OpenSubKey(
            _keyPath,
            RegistryKeyPermissionCheck.ReadWriteSubTree,
            RegistryRights.ReadPermissions | RegistryRights.ChangePermissions
        )) {
            if (key is not null) {
                var security = key.GetAccessControl();
                security.RemoveAccessRuleAll(DenySetValue());
                key.SetAccessControl(security);
            }
        }

        Registry.CurrentUser.DeleteSubKeyTree(_keyPath, throwOnMissingSubKey: false);
    }

    [Fact]
    public void Apply_On_WritesTheQuotedPathAndMinimized() {
        var autostart = new AutostartService(ExePath, _keyPath);

        autostart.Apply(true).Should().BeTrue();

        using var key = Registry.CurrentUser.OpenSubKey(_keyPath);
        key.Should().NotBeNull();
        key.GetValue("Ondine").Should().Be("\"C:\\Program Files\\Oire\\Ondine\\Ondine.exe\" --minimized");
        key.GetValueKind("Ondine").Should().Be(RegistryValueKind.String);
        autostart.IsEnabled.Should().BeTrue();
    }

    [Fact]
    public void Apply_Off_RemovesTheValueAndLeavesTheOthers() {
        using (var key = Registry.CurrentUser.CreateSubKey(_keyPath)) {
            key.SetValue("Other program", @"C:\Other\other.exe");
        }

        var autostart = new AutostartService(ExePath, _keyPath);
        autostart.Apply(true).Should().BeTrue();

        autostart.Apply(false).Should().BeTrue();

        using var after = Registry.CurrentUser.OpenSubKey(_keyPath);
        after!.GetValue("Ondine").Should().BeNull();
        after.GetValue("Other program").Should().Be(@"C:\Other\other.exe");
        autostart.IsEnabled.Should().BeFalse();
    }

    [Fact]
    public void Apply_Off_WithNothingWritten_SucceedsAndCreatesNoKey() {
        var autostart = new AutostartService(ExePath, _keyPath);

        autostart.Apply(false).Should().BeTrue();

        autostart.IsEnabled.Should().BeFalse();
        using var key = Registry.CurrentUser.OpenSubKey(_keyPath);
        key.Should().BeNull();
    }

    [Fact]
    public void Apply_On_AnExePathWithSpaces_IsQuotedWhole() {
        const string spaced = @"C:\Users\Test User\My Apps\Ondine Beta\Ondine.exe";
        var autostart = new AutostartService(spaced, _keyPath);

        autostart.Apply(true).Should().BeTrue();

        autostart.Command.Should().Be($"\"{spaced}\" --minimized");
        using var key = Registry.CurrentUser.OpenSubKey(_keyPath);
        key!.GetValue("Ondine").Should().Be($"\"{spaced}\" --minimized");
    }

    [Fact]
    public void Apply_On_RewritesAnEntryForAnotherFolder() {
        new AutostartService(@"C:\Old place\Ondine.exe", _keyPath).Apply(true).Should().BeTrue();

        new AutostartService(ExePath, _keyPath).Apply(true).Should().BeTrue();

        using var key = Registry.CurrentUser.OpenSubKey(_keyPath);
        key!.GetValue("Ondine").Should().Be($"\"{ExePath}\" --minimized");
    }

    [Fact]
    public void Apply_On_AKeyThatRefusesWrites_ReturnsFalse() {
        using (var key = Registry.CurrentUser.CreateSubKey(_keyPath)) {
            var security = key.GetAccessControl();
            security.AddAccessRule(DenySetValue());
            key.SetAccessControl(security);
        }

        var autostart = new AutostartService(ExePath, _keyPath);

        autostart.Apply(true).Should().BeFalse();
        autostart.IsEnabled.Should().BeFalse();
    }

    [Fact]
    public void TheDefaults_AreTheRunKeyAndThisProgram() {
        AutostartService.RunKeyPath.Should().Be(@"Software\Microsoft\Windows\CurrentVersion\Run");
        AutostartService.ValueName.Should().Be("Ondine");

        // Only built, never applied: the real Run key isn't touched.
        new AutostartService().Command.Should().Be($"\"{Environment.ProcessPath}\" --minimized");
    }

    [Fact]
    public void TheTestKey_IsGoneAfterATestThatDeniedWrites() {
        Apply_On_AKeyThatRefusesWrites_ReturnsFalse();

        Dispose();

        using var key = Registry.CurrentUser.OpenSubKey(_keyPath);
        key.Should().BeNull("the test cleans up after itself");
    }

    private static RegistryAccessRule DenySetValue() =>
        new(WindowsIdentity.GetCurrent().User!, RegistryRights.SetValue, AccessControlType.Deny);
}
