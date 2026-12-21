using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using AwesomeAssertions;
using Oire.Ondine.Services;
using Oire.Ondine.Utils;
using App = Oire.Ondine.Utils.Constants.App;

namespace Oire.Ondine.Tests;

/// <summary>
/// Reads the installer script, its message files and Build-Installer.ps1 as text from the source
/// tree (found from this file's path; <c>installer\</c> is not copied to the build output). There is
/// no Inno Setup parser here: matching lines is enough. Adapted from PlanCake's
/// (https://github.com/Oire/plan-cake, <c>tests/PlanCake.Tests/InstallerTests.cs</c>).
/// </summary>
public partial class InstallerTests {
    private static readonly byte[] Utf8Bom = [0xEF, 0xBB, 0xBF];

    /// <summary>The open command of every file type and URL type Ondine registers, as Inno Setup writes it.</summary>
    private const string OpenCommand = @"ValueData: """"""{app}\{#MyAppExeName}"""" """"%1""""""";

    public static TheoryData<string> Languages => new(LanguageCodes());

    [Theory]
    [MemberData(nameof(Languages))]
    public void CustomMessages_HaveTheSameKeysAsEnglish(string code) {
        var english = CustomMessageKeys("en");

        english.Should().NotBeEmpty();
        CustomMessageKeys(code).Should().BeEquivalentTo(english,
            "Custom.{0}.isl must define every message of Custom.en.isl, and no other", code);
    }

    [Theory]
    [MemberData(nameof(Languages))]
    public void CustomMessages_HaveNoEmptyMessage(string code) {
        CustomMessages(code).Where(message => message.Value.Length == 0).Select(message => message.Key)
            .Should().BeEmpty("Custom.{0}.isl must translate every message", code);
    }

    [Fact]
    public void Script_StartsWithAUtf8Bom() {
        StartsWithBom(ScriptPath()).Should().BeTrue(
            "ISCC reads a script without a BOM in the ANSI code page");
    }

    [Theory]
    [MemberData(nameof(Languages))]
    public void CustomMessages_StartWithAUtf8Bom(string code) {
        StartsWithBom(IslPath(code)).Should().BeTrue(
            "Inno Setup reads Custom.{0}.isl as UTF-8 only with a BOM", code);
    }

    [Fact]
    public void CustomMessages_ExistForEveryInterfaceLanguage() {
        LanguageCodes().Should().BeEquivalentTo(LanguageList.SupportedCodes,
            "Setup speaks the same languages as Ondine");
    }

    [Theory]
    [MemberData(nameof(Languages))]
    public void Languages_HaveALineWithTheirCustomMessages(string code) {
        var line = SectionLines(File.ReadLines(ScriptPath()), "Languages")
            .SingleOrDefault(candidate => candidate.StartsWith($@"Name: ""{code}"";", StringComparison.Ordinal));

        line.Should().NotBeNull("every Custom.<code>.isl needs its [Languages] line");
        line.Should().EndWith($@",Languages\Custom.{code}.isl""",
            "the custom messages come after Inno Setup's own messages for the language");
    }

    [Fact]
    public void Languages_UseInnoSetupsOwnMessagesFirst() {
        var lines = SectionLines(File.ReadLines(ScriptPath()), "Languages").ToList();

        lines.Should().Contain(@"Name: ""en""; MessagesFile: ""compiler:Default.isl,Languages\Custom.en.isl""");
        lines.Where(line => !line.StartsWith(@"Name: ""en""", StringComparison.Ordinal))
            .Should().OnlyContain(line => line.Contains(@"MessagesFile: ""compiler:Languages\", StringComparison.Ordinal));
    }

    [Fact]
    public void Files_MatchTheShippedItemsOfTheBuildScript() {
        FileItems().Should().BeEquivalentTo(ShippedItems(),
            "[Files] in ondine.iss and $ShippedItems in Build-Installer.ps1 list what ships");
    }

    [Fact]
    public void Files_ShipTheExeTheSoundsTheManualAndTheLicenses() {
        ShippedItems().Should().Contain(
            [$"{AssemblyName()}.exe", "sounds", "help", "LICENSE.txt", "THIRD-PARTY-NOTICES.txt"]);
    }

    [Fact]
    public void Files_LeaveWxKitsNativeLibraryOut_AndSetupDeletesTheOneEarlierBuildsLeft() {
        ShippedItems().Should().NotContain("wxkitnative.dll", "the AOT publish links wxWidgets into the exe");
        SectionLines(File.ReadLines(ScriptPath()), "InstallDelete").Should().Contain(
            @"Type: files; Name: ""{app}\wxkitnative.dll""");
    }

    [Fact]
    public void Files_ShipTheWholeHelpFolder() {
        SectionLines(File.ReadLines(ScriptPath()), "Files").Should().Contain(
            @"Source: ""{#SourcePath}\help\*""; DestDir: ""{app}\help""; Flags: ignoreversion recursesubdirs createallsubdirs",
            "every language's manual, and anything a manual links to, ships under help\\");
    }

    [Fact]
    public void Files_TakeEverythingFromThePublishFolderTheBuildScriptWrites() {
        Define("SourcePath").Should().Be(@"..\src\Ondine\bin\Release\publish");
        File.ReadAllText(BuildScriptPath()).Should()
            .Contain(@"$BuildOutputPath = Join-Path $ProjectDir ""bin\Release""")
            .And.Contain(@"$PublishOutputPath = Join-Path $BuildOutputPath ""publish""");
    }

    [Fact]
    public void Setup_ShowsOndinesIcon_AndTheManualsCopyOfIt() {
        var setup = SectionLines(File.ReadLines(ScriptPath()), "Setup").ToList();

        setup.Should().Contain(@"SetupIconFile=..\src\Ondine\ondine.ico")
            .And.Contain(@"WizardSmallImageFile=..\src\Ondine\help\logo.png");
        File.Exists(Path.Combine(InstallerFolder(), "..", "src", "Ondine", "ondine.ico")).Should().BeTrue();
        File.Exists(Path.Combine(InstallerFolder(), "..", "src", "Ondine", "help", "logo.png")).Should().BeTrue();
    }

    [Fact]
    public void ExeName_IsTheAssemblysName() {
        Define("MyAppExeName").Should().Be($"{AssemblyName()}.exe");
    }

    [Fact]
    public void InstallFolder_IsOireOndineUnderProgramFiles() {
        Define("MyAppCompany").Should().Be(App.ManufacturerNameShort);
        Define("MyAppName").Should().Be(App.Name);
        SectionLines(File.ReadLines(ScriptPath()), "Setup")
            .Should().Contain(@"DefaultDirName={autopf}\{#MyAppCompany}\{#MyAppName}");
    }

    [Fact]
    public void Icons_TheStartMenuShortcutIsTheOneToastsUse() {
        var expectedName = $@"{{autoprograms}}\{Path.ChangeExtension(App.ToastShortcutPath, null)}";
        var shortcut = SectionLines(File.ReadLines(ScriptPath()), "Icons")
            .SingleOrDefault(line => line.Contains("AppUserModelID:", StringComparison.Ordinal));

        shortcut.Should().NotBeNull("toasts need a Start-menu shortcut that carries the AppUserModelID");
        Field(shortcut!, "Name").Should().Be(expectedName,
            "ToastShortcut.Resolve looks for App.ToastShortcutPath in the Programs folders");
        Field(shortcut!, "AppUserModelID").Should().Be(App.AppUserModelId);
        Field(shortcut!, "Filename").Should().Be(@"{app}\{#MyAppExeName}");
    }

    [Fact]
    public void Icons_TheManualShortcutOpensTheManualInSetupsLanguage() {
        var shortcut = SectionLines(File.ReadLines(ScriptPath()), "Icons")
            .SingleOrDefault(line => line.Contains("{cm:ManualShortcut}", StringComparison.Ordinal));

        shortcut.Should().NotBeNull("the Start menu has a shortcut to the user manual");
        Field(shortcut!, "Name").Should().Be(@"{autoprograms}\Oire\{cm:ManualShortcut}",
            "it sits beside Ondine's own shortcut");
        Field(shortcut!, "Filename").Should().Be(
            $@"{{app}}\{ManualLocator.HelpFolderName}\{{language}}\{ManualLocator.ManualFileName}");
        Field(shortcut!, "AppUserModelID").Should().BeNull("only Ondine's own shortcut carries the toasts' identity");
    }

    /// <summary>The manual shortcut names <c>help\{language}</c>, so every Setup language needs its manual.</summary>
    [Theory]
    [MemberData(nameof(Languages))]
    public void Languages_EachHaveAManual(string code) {
        var manual = Path.Combine(Path.GetDirectoryName(InstallerFolder())!, "src", "Ondine",
            ManualLocator.HelpFolderName, code, ManualLocator.ManualFileName);

        File.Exists(manual).Should().BeTrue(@"the Start-menu shortcut opens help\{0}\manual.html", code);
    }

    [Fact]
    public void BuildScript_ChecksTheManualsArePublished() {
        File.ReadAllText(BuildScriptPath()).Should()
            .Contain(@"Join-Path $PublishOutputPath ""help\$($Language.Name)\manual.html""");
    }

    [Fact]
    public void Registry_RemovesTheAutostartValueOnUninstall() {
        var line = RegistryLines().SingleOrDefault(candidate =>
            candidate.Contains($@"Subkey: ""{AutostartService.RunKeyPath}""", StringComparison.Ordinal));

        line.Should().NotBeNull();
        Field(line!, "Root").Should().Be("HKCU", "AutostartService writes the user's Run key");
        Field(line!, "ValueName").Should().Be(AutostartService.ValueName);
        Field(line!, "ValueType").Should().Be("none", "Setup never turns starting with Windows on");
        Field(line!, "Flags").Should().Be("uninsdeletevalue dontcreatekey");
    }

    [Fact]
    public void Registry_ListsOndineUnderRegisteredApplications() {
        RegistryLines().Should().Contain(line =>
            line.StartsWith("Root: HKA;", StringComparison.Ordinal)
            && line.Contains(@"Subkey: ""Software\RegisteredApplications""", StringComparison.Ordinal)
            && line.Contains(@"ValueName: ""{#RegisteredAppName}""", StringComparison.Ordinal)
            && line.Contains(@"ValueData: ""{#CapabilitiesKey}""", StringComparison.Ordinal)
            && line.Contains("Flags: uninsdeletevalue", StringComparison.Ordinal));
    }

    [Fact]
    public void Registry_DeclaresTheTorrentFileTypeAndTheMagnetLinksAsCapabilities() {
        RegistryLines().Should().Contain(line =>
            line.Contains(@"Subkey: ""{#CapabilitiesKey}\FileAssociations""", StringComparison.Ordinal)
            && line.Contains(@"ValueName: "".torrent""", StringComparison.Ordinal)
            && line.Contains(@"ValueData: ""{#TorrentProgId}""", StringComparison.Ordinal));
        RegistryLines().Should().Contain(line =>
            line.Contains(@"Subkey: ""{#CapabilitiesKey}\URLAssociations""", StringComparison.Ordinal)
            && line.Contains(@"ValueName: ""magnet""", StringComparison.Ordinal)
            && line.Contains(@"ValueData: ""{#MagnetProgId}""", StringComparison.Ordinal));
        Define("TorrentProgId").Should().Be("Ondine.Torrent");
    }

    [Fact]
    public void Registry_AddsTheFileTypeToOpenWithProgids() {
        RegistryLines().Should().Contain(line =>
            line.Contains(@"Subkey: ""Software\Classes\.torrent\OpenWithProgids""", StringComparison.Ordinal)
            && line.Contains(@"ValueName: ""{#TorrentProgId}""", StringComparison.Ordinal)
            && line.Contains("uninsdeletevalue", StringComparison.Ordinal));
    }

    [Fact]
    public void Registry_NeverWritesTheExtensionsDefaultValue() {
        // The extension's own key, under any root and in any case: HKCR\.torrent as well as
        // HKLM\Software\Classes\.TORRENT.
        var extensionKeys = RegistryLines().Where(line => ExtensionKey().IsMatch(line)).ToList();

        extensionKeys.Should().ContainSingle("the installer creates the .torrent key to clean it up");
        extensionKeys.Should().OnlyContain(line => !line.Contains("ValueType:", StringComparison.OrdinalIgnoreCase)
                && !line.Contains("ValueName:", StringComparison.OrdinalIgnoreCase),
            "a value on the extension's key would take .torrent files away from the program the user chose");
    }

    [Fact]
    public void Registry_MagnetProgIdIsAUrlType() {
        RegistryLines().Should().Contain(line =>
            line.Contains(@"Subkey: ""Software\Classes\{#MagnetProgId}""", StringComparison.Ordinal)
            && line.Contains(@"ValueName: ""URL Protocol""", StringComparison.Ordinal));
    }

    [Fact]
    public void Registry_WritesTheMagnetKeyOnlyWhenNoOtherProgramHandlesMagnetLinks() {
        var magnetLines = RegistryLines().Where(line => MagnetKey().IsMatch(line)).ToList();

        magnetLines.Should().NotBeEmpty();
        magnetLines.Should().Contain(line => line.Contains(@"ValueName: ""URL Protocol""", StringComparison.Ordinal));
        magnetLines.Should().OnlyContain(line => line.EndsWith("Check: MagnetSchemeIsFree", StringComparison.Ordinal),
            "writing the magnet key over another program's would take magnet links away from it");
        magnetLines.Should().OnlyContain(line => !line.Contains("uninsdelete", StringComparison.Ordinal),
            "the uninstaller deletes the key only while it's still Ondine's (RemoveMagnetScheme)");
    }

    [Fact]
    public void Registry_DefinesNoVerbButOpen() {
        RegistryLines()
            .Where(line => line.Contains(@"\shell\", StringComparison.Ordinal))
            .Should().OnlyContain(line => line.Contains(@"\shell\open\command""", StringComparison.Ordinal));
    }

    [Fact]
    public void Registry_QuotesTheArgumentInEveryOpenCommand() {
        var commands = RegistryLines()
            .Where(line => line.Contains(@"\shell\open\command""", StringComparison.Ordinal))
            .ToList();

        // The torrent file type, the magnet URL type, the magnet key and the Applications entry.
        commands.Should().HaveCount(4);
        commands.Should().OnlyContain(line => line.Contains(OpenCommand, StringComparison.Ordinal));
    }

    [Fact]
    public void Setup_DownloadsNoDependency() {
        var code = File.ReadAllText(ScriptPath());

        DependencyCall().IsMatch(code).Should().BeFalse("ondine.exe is a Native AOT build with the .NET runtime in it");
        code.Should().NotContain("CodeDependencies.iss");
        File.Exists(Path.Combine(InstallerFolder(), "CodeDependencies.iss")).Should().BeFalse();
    }

    [Fact]
    public void Project_PublishesNativeAot_SinceSetupInstallsNoRuntime() {
        var project = File.ReadAllText(Path.Combine(InstallerFolder(), "..", "src", "Ondine", "Ondine.csproj"));

        project.Should().Contain("<PublishAot>true</PublishAot>")
            .And.NotContain("<PublishSingleFile>", "single-file is the framework-dependent build Setup no longer supports");
    }

    [Fact]
    public void BuildScript_MakesTheAppcastAndDeploys_ForTheAppcastAddressTheAppReads() {
        var script = File.ReadAllText(BuildScriptPath());

        script.Should().Contain("[switch]$Appcast").And.Contain("[switch]$Deploy");
        script.Should().Contain("netsparkle-generate-appcast @AppcastArgs");
        script.Should().Contain("\"--os\", \"windows\"").And.Contain("\"--file-version\", $Version");
        new Uri(App.AppcastUrl).GetLeftPart(UriPartial.Authority).Should().Be(BaseUrl(script),
            "the appcast lists installers at the base address, beside itself");
        Path.GetFileName(new Uri(App.AppcastUrl).AbsolutePath).Should().Be("appcast.xml");
    }

    [Fact]
    public void BuildScript_RefusesAnAppcastSignedWithAKeyTheAppDoesntHave() {
        File.ReadAllText(BuildScriptPath()).Should().Contain("Utils\\Constants\\App.cs").And
            .Contain("is not App.UpdatePublicKey");
    }

    [Fact]
    public void DeployExample_NamesTheHostAndThePath_AndTheRealOnesAreIgnored() {
        var example = File.ReadAllText(Path.Combine(InstallerFolder(), "deploy.example.json"));
        var ignored = File.ReadAllLines(Path.Combine(InstallerFolder(), "..", ".gitignore"))
            .Select(static line => line.Trim()).ToList();

        example.Should().Contain("\"SshHost\"").And.Contain("\"RemotePath\"");
        ignored.Should().Contain(["keys/", "installer/deploy.json", "installer/signing.json", "installer/Output/"],
            "the signing key, the deploy host and the release output are never committed");
    }

    private static string BaseUrl(string script) =>
        BaseUrlLine().Match(script) is { Success: true } match ? match.Groups[1].Value : String.Empty;

    [GeneratedRegex(@"\[string\]\$BaseUrl = ""([^""]+)""")]
    private static partial Regex BaseUrlLine();

    private static string InstallerFolder([CallerFilePath] string testFile = "") {
        var root = Path.GetDirectoryName(Path.GetDirectoryName(Path.GetDirectoryName(testFile)))!;
        return Path.Combine(root, "installer");
    }

    private static string AssemblyName() => typeof(App).Assembly.GetName().Name!;

    /// <summary>A <c>[Registry]</c> line whose subkey is the <c>.torrent</c> extension's own key.</summary>
    [GeneratedRegex(@"Subkey:\s*""(?:Software\\Classes\\)?\.torrent""",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ExtensionKey();

    /// <summary>A <c>[Registry]</c> line on the <c>magnet</c> scheme's own key or below it.</summary>
    [GeneratedRegex(@"Subkey:\s*""(?:Software\\Classes\\)?magnet(?:\\[^""]*)?""",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex MagnetKey();

    /// <summary>A use of InnoDependencyInstaller, such as <c>Dependency_AddDotNet100;</c>.</summary>
    [GeneratedRegex(@"\bDependency_\w+", RegexOptions.CultureInvariant)]
    private static partial Regex DependencyCall();

    /// <summary>The list in <c>$ShippedItems = @("…", "…")</c>.</summary>
    [GeneratedRegex(@"^\$ShippedItems\s*=\s*@\((?<items>[^)]*)\)", RegexOptions.Multiline | RegexOptions.CultureInvariant)]
    private static partial Regex ShippedItemsLine();

    private static string ScriptPath() => Path.Combine(InstallerFolder(), "ondine.iss");

    private static string BuildScriptPath() => Path.Combine(InstallerFolder(), "Build-Installer.ps1");

    private static string IslPath(string code) =>
        Path.Combine(InstallerFolder(), "Languages", $"Custom.{code}.isl");

    private static IEnumerable<string> LanguageCodes() =>
        Directory.GetFiles(Path.Combine(InstallerFolder(), "Languages"), "Custom.*.isl")
            .Select(path => Path.GetFileNameWithoutExtension(path)["Custom.".Length..])
            .Order(StringComparer.Ordinal);

    private static bool StartsWithBom(string path) {
        var bytes = File.ReadAllBytes(path);
        return bytes.AsSpan().StartsWith(Utf8Bom);
    }

    /// <summary>The <c>[CustomMessages]</c> of a <c>Custom.&lt;code&gt;.isl</c> file, key and text.</summary>
    private static List<KeyValuePair<string, string>> CustomMessages(string code) =>
        SectionLines(File.ReadLines(IslPath(code)), "CustomMessages")
            .Where(line => line.Contains('=', StringComparison.Ordinal))
            .Select(line => {
                var equals = line.IndexOf('=', StringComparison.Ordinal);
                return KeyValuePair.Create(line[..equals].Trim(), line[(equals + 1)..].Trim());
            })
            .ToList();

    private static List<string> CustomMessageKeys(string code) =>
        CustomMessages(code).Select(message => message.Key).ToList();

    private static List<string> RegistryLines() =>
        SectionLines(File.ReadLines(ScriptPath()), "Registry").ToList();

    /// <summary>
    /// The top-level item of the publish folder each <c>[Files]</c> line takes:
    /// <c>{#SourcePath}\sounds\*</c> is <c>sounds</c>.
    /// </summary>
    private static List<string> FileItems() {
        const string prefix = @"{#SourcePath}\";

        return SectionLines(File.ReadLines(ScriptPath()), "Files")
            .Select(line => Field(line, "Source"))
            .Select(source => {
                source.Should().StartWith(prefix, "everything that ships comes from the publish folder");
                var relative = source![prefix.Length..]
                    .Replace("{#MyAppExeName}", $"{AssemblyName()}.exe", StringComparison.Ordinal);
                return relative.Split('\\')[0];
            })
            .ToList();
    }

    /// <summary>The items of <c>$ShippedItems</c> in Build-Installer.ps1.</summary>
    private static List<string> ShippedItems() {
        var match = ShippedItemsLine().Match(File.ReadAllText(BuildScriptPath()));
        match.Success.Should().BeTrue("Build-Installer.ps1 lists what ships in $ShippedItems");

        return match.Groups["items"].Value.Split(',')
            .Select(item => item.Trim().Trim('"'))
            .ToList();
    }

    /// <summary>The value of a <c>#define Name "value"</c> line in <c>ondine.iss</c>.</summary>
    private static string? Define(string name) {
        var prefix = $"#define {name} ";

        return File.ReadLines(ScriptPath())
            .Where(line => line.StartsWith(prefix, StringComparison.Ordinal))
            .Select(line => line[prefix.Length..].Trim().Trim('"'))
            .FirstOrDefault();
    }

    /// <summary>
    /// One parameter of an Inno Setup entry (<c>Name: "…"; Filename: "…"</c>), without its quotes; null when the
    /// entry doesn't have it. Doubled quotes inside a value are left as they are.
    /// </summary>
    private static string? Field(string line, string name) =>
        line.Split("; ")
            .Select(part => part.Trim())
            .Where(part => part.StartsWith($"{name}:", StringComparison.Ordinal))
            .Select(part => part[(name.Length + 1)..].Trim())
            .Select(value => value.Length >= 2 && value.StartsWith('"') && value.EndsWith('"') ? value[1..^1] : value)
            .FirstOrDefault();

    /// <summary>
    /// The lines of one <c>[Section]</c>, without blank lines and <c>;</c> comments. A section ends
    /// at the next section header or preprocessor line.
    /// </summary>
    private static IEnumerable<string> SectionLines(IEnumerable<string> lines, string section) {
        var inside = false;

        foreach (var raw in lines) {
            var line = raw.Trim().TrimStart('﻿');

            if (line.StartsWith('[') || line.StartsWith('#')) {
                inside = line.Equals($"[{section}]", StringComparison.Ordinal);
                continue;
            }

            if (inside && line.Length > 0 && !line.StartsWith(';')) {
                yield return line;
            }
        }
    }
}
