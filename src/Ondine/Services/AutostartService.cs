using System.Security;
using Microsoft.Win32;
using Serilog;
using App = Oire.Ondine.Utils.Constants.App;

namespace Oire.Ondine.Services;

/// <summary>
/// Starts Ondine with Windows through the user's Run key: the value <c>Ondine</c> under
/// <c>HKCU\Software\Microsoft\Windows\CurrentVersion\Run</c>, holding <c>"&lt;exe&gt;" --minimized</c>.
/// </summary>
/// <remarks>
/// <c>--minimized</c> starts Ondine in the tray when close to tray is on, and minimized otherwise.
/// </remarks>
internal sealed class AutostartService: IAutostart {
    /// <summary>The user's Run key, under <c>HKEY_CURRENT_USER</c>.</summary>
    public const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";

    private readonly string _keyPath;

    /// <summary>The entry for the running copy of Ondine, in the user's Run key.</summary>
    public AutostartService()
        : this(Environment.ProcessPath ?? throw new InvalidOperationException("Ondine's own path is unknown.")) {
    }

    /// <summary>The entry for <paramref name="exePath"/>, in <paramref name="keyPath"/> under <c>HKEY_CURRENT_USER</c>.</summary>
    /// <param name="exePath">The program Windows starts.</param>
    /// <param name="keyPath">The key, which tests point at a key of their own.</param>
    public AutostartService(string exePath, string keyPath = RunKeyPath) {
        ArgumentException.ThrowIfNullOrWhiteSpace(exePath);
        ArgumentException.ThrowIfNullOrWhiteSpace(keyPath);
        _keyPath = keyPath;
        Command = $"\"{exePath}\" {InputParser.MinimizedSwitch}";
    }

    /// <summary>The name of the value in the Run key.</summary>
    public static string ValueName => App.Name;

    /// <summary>What the value holds: the quoted program path and <c>--minimized</c>.</summary>
    public string Command { get; }

    public bool IsEnabled {
        get {
            try {
                using var key = Registry.CurrentUser.OpenSubKey(_keyPath);

                return key?.GetValue(ValueName) is not null;
            } catch (Exception ex) when (ex is SecurityException or UnauthorizedAccessException or IOException) {
                Log.Warning(ex, "Autostart: the Run entry couldn't be read");

                return false;
            }
        }
    }

    public bool Apply(bool enabled) {
        try {
            if (enabled) {
                using var key = Registry.CurrentUser.CreateSubKey(_keyPath, writable: true);

                // Rewritten when it points elsewhere, as after Ondine was installed in another folder.
                if (!String.Equals(key.GetValue(ValueName) as string, Command, StringComparison.OrdinalIgnoreCase)) {
                    key.SetValue(ValueName, Command, RegistryValueKind.String);
                    Log.Information("Autostart: Ondine now starts with Windows");
                }
            } else {
                using var key = Registry.CurrentUser.OpenSubKey(_keyPath, writable: true);
                if (key?.GetValue(ValueName) is not null) {
                    key.DeleteValue(ValueName, throwOnMissingValue: false);
                    Log.Information("Autostart: Ondine no longer starts with Windows");
                }
            }

            return true;
        } catch (Exception ex) when (ex is SecurityException or UnauthorizedAccessException or IOException) {
            Log.Warning(ex, "Autostart: the Run entry couldn't be {Action}", enabled ? "written" : "removed");

            return false;
        }
    }
}
