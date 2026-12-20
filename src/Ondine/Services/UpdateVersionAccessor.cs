using NetSparkleUpdater.Interfaces;
using App = Oire.Ondine.Utils.Constants.App;

namespace Oire.Ondine.Services;

/// <summary>
/// Gives NetSparkle the version Ondine compares the appcast with. NetSparkle's own accessors read the entry
/// assembly's file, which a Native AOT publish doesn't have and which in the tests isn't Ondine's; this one is handed
/// the version the About box shows.
/// </summary>
internal sealed class UpdateVersionAccessor(string version): IAssemblyAccessor {
    public string AssemblyCompany => "Oire Software";

    public string AssemblyCopyright => String.Empty;

    public string AssemblyDescription => String.Empty;

    public string AssemblyTitle => App.Name;

    public string AssemblyProduct => App.Name;

    public string AssemblyVersion { get; } = version ?? throw new ArgumentNullException(nameof(version));
}
