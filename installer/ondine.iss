; Ondine Inno Setup installer script
; Copyright © 2026 Oire Software.
;
; Build it with Build-Installer.ps1, which publishes the app and then runs ISCC on this file.
; Saved as UTF-8 with a BOM: without one ISCC reads the script in the ANSI code page.

#define MyAppName "Ondine"
#define MyAppPublisher "Oire Software"
#define MyAppCompany "Oire"
#define MyAppFolderName "Ondine"
#define MyAppURL "https://github.com/Oire/ondine"
#define MyAppSupportURL "https://github.com/Oire/ondine/issues"
#define MyAppUpdatesURL "https://ondine.oire.dev"
#define MyAppExeName "ondine.exe"

; Ondine's value name under Software\RegisteredApplications, which Default apps lists.
#define RegisteredAppName "Ondine"

; The file type (ProgID) Ondine registers for .torrent files, and the one for magnet: links.
#define TorrentProgId "Ondine.Torrent"
#define MagnetProgId "Ondine.Magnet"

; Ondine's own registry keys, from the same names as the folders. The parent keys and the
; capabilities key must spell them alike, or uninsdeletekeyifempty leaves the parents behind.
#define CompanyKey "Software\" + MyAppCompany
#define AppKey CompanyKey + "\" + MyAppFolderName

; Where Ondine lists its capabilities for Default apps.
#define CapabilitiesKey AppKey + "\Capabilities"

; The publish folder Build-Installer.ps1 writes to (relative to this script).
#define SourcePath "..\src\Ondine\bin\Release\publish"

; The version comes from the published executable, which GitVersion stamped.
#define MyAppVersion GetVersionNumbersString(SourcePath + "\" + MyAppExeName)

[Setup]
; The AppId identifies Ondine to Windows and to winget across every version: never change it.
AppId={{33A2A892-0D45-4775-ADB0-A61CEF2F2664}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppVerName={#MyAppName} {#MyAppVersion}
AppPublisher={#MyAppPublisher}
AppPublisherURL={#MyAppURL}
AppSupportURL={#MyAppSupportURL}
AppUpdatesURL={#MyAppUpdatesURL}
AppCopyright=Copyright © 2026 {#MyAppPublisher}.
VersionInfoVersion={#MyAppVersion}

; Installation directory
DefaultDirName={autopf}\{#MyAppCompany}\{#MyAppName}
; No program group page: Ondine's shortcut sits where App.ToastShortcutPath says, with the manual's
; beside it in Oire\ (see [Icons]).
DisableProgramGroupPage=yes

; Output configuration
OutputDir=Output
OutputBaseFilename=ondine-v{#MyAppVersion}-setup
Compression=lzma2/ultra64
SolidCompression=yes
WizardStyle=modern

; Code signing: Build-Installer.ps1 passes /DSign and the "azure" sign tool command when
; installer\signing.json exists. SignedUninstaller signs the uninstaller too.
#ifdef Sign
SignTool=azure
SignedUninstaller=yes
#endif

; Ondine has no icon of its own yet, so the wizard keeps Inno Setup's, and the shortcuts and
; Apps & features take the exe's.

; Uninstall configuration
UninstallDisplayName={#MyAppName} {#MyAppVersion}
UninstallDisplayIcon={app}\{#MyAppExeName}

; System requirements: the app targets Windows 10 version 2004 (net10.0-windows10.0.19041.0),
; x64 only.
MinVersion=10.0.19041
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible

; License file
LicenseFile=..\LICENSE

; Privileges: Ondine installs for everyone, under Program Files, with its file associations in
; HKLM and its shortcuts in the all-users Start menu, the first place ToastShortcut.Resolve looks.
; The {auto...} constants and HKA keep every path right in a per-user install as well.
PrivilegesRequired=admin
; The one per-user area is the Run value Ondine writes itself, which the uninstaller removes
; (see [Registry]). It belongs to the user who runs the uninstaller, as the data folder does.
UsedUserAreasWarning=no
; No Ready to Install page: it only repeated the choices just made. Installing starts from the
; Select Additional Tasks page, whose button says Install (CurPageChanged), and the .NET Runtime
; Setup downloads shows on its own download page (CodeDependencies.iss).
DisableReadyPage=yes

; Ondine registers itself for .torrent files and magnet: links (see [Registry]); tell Explorer
; to reload the file associations.
ChangesAssociations=yes

; Language options
ShowLanguageDialog=yes

[Languages]
Name: "en"; MessagesFile: "compiler:Default.isl,Languages\Custom.en.isl"
Name: "ru"; MessagesFile: "compiler:Languages\Russian.isl,Languages\Custom.ru.isl"
Name: "uk"; MessagesFile: "compiler:Languages\Ukrainian.isl,Languages\Custom.uk.isl"
Name: "fr"; MessagesFile: "compiler:Languages\French.isl,Languages\Custom.fr.isl"
Name: "he"; MessagesFile: "compiler:Languages\Hebrew.isl,Languages\Custom.he.isl"
Name: "de"; MessagesFile: "compiler:Languages\German.isl,Languages\Custom.de.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[Files]
; The same set as $ShippedItems in Build-Installer.ps1 (InstallerTests checks). The single-file
; publish leaves these beside the exe: wxKit's native library, which a single-file bundle cannot
; hold, the sounds of the background events, the user manual (help\<code>\manual.html, which
; Help > User manual opens in the browser), and Ondine's license and the third-party notices.
Source: "{#SourcePath}\{#MyAppExeName}"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#SourcePath}\wxkitnative.dll"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#SourcePath}\LICENSE.txt"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#SourcePath}\THIRD-PARTY-NOTICES.txt"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#SourcePath}\sounds\*"; DestDir: "{app}\sounds"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "{#SourcePath}\help\*"; DestDir: "{app}\help"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
; The shortcut Windows needs for Ondine's notifications: App.ToastShortcutPath (Oire\Ondine.lnk
; in a Programs folder of the Start menu) carrying App.AppUserModelId. Without it wxWidgets makes
; one itself, and rewrites one with another AppUserModelID (InstallerTests checks both match).
Name: "{autoprograms}\Oire\Ondine"; Filename: "{app}\{#MyAppExeName}"; Comment: "{cm:AppDescription}"; AppUserModelID: "Oire.Ondine"
; The manual in the language Setup ran in, beside Ondine's shortcut: the [Languages] names are the
; help\<code> folders (InstallerTests checks each has its manual). It carries no AppUserModelID, so
; it never takes the place of the shortcut above.
Name: "{autoprograms}\Oire\{cm:ManualShortcut}"; Filename: "{app}\help\{language}\manual.html"
Name: "{autodesktop}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; Comment: "{cm:AppDescription}"; Tasks: desktopicon

[Registry]
; Ondine as one of the programs that open .torrent files and magnet: links: a file type, an entry
; in the extension's OpenWithProgids, a URL type for magnet links, an Applications entry, and
; capabilities listed under RegisteredApplications, so Ondine shows in Open with and in Default
; apps.
; - The extension's default value is never written: it would take .torrent files away from the
;   program the user or Windows picked. The user makes Ondine the default in Default apps.
; - The magnet key itself is written only when no other program handles magnet links
;   (MagnetSchemeIsFree); otherwise the user picks Ondine for them in Default apps too.
; - The parent keys come first because Inno Setup uninstalls in reverse order, so an emptied key
;   is checked after its children are gone.
; - HKA is HKLM\Software\Classes for an install for everyone, HKCU's for a per-user one.
Root: HKA; Subkey: "Software\Classes\{#TorrentProgId}"; ValueType: string; ValueName: ""; ValueData: "{cm:TorrentFileType}"; Flags: uninsdeletekey
Root: HKA; Subkey: "Software\Classes\{#TorrentProgId}\DefaultIcon"; ValueType: string; ValueName: ""; ValueData: "{app}\{#MyAppExeName},0"
Root: HKA; Subkey: "Software\Classes\{#TorrentProgId}\shell\open\command"; ValueType: string; ValueName: ""; ValueData: """{app}\{#MyAppExeName}"" ""%1"""
Root: HKA; Subkey: "Software\Classes\.torrent"; Flags: uninsdeletekeyifempty
Root: HKA; Subkey: "Software\Classes\.torrent\OpenWithProgids"; ValueType: string; ValueName: "{#TorrentProgId}"; ValueData: ""; Flags: uninsdeletevalue uninsdeletekeyifempty
Root: HKA; Subkey: "Software\Classes\{#MagnetProgId}"; ValueType: string; ValueName: ""; ValueData: "URL:{cm:MagnetLinkType}"; Flags: uninsdeletekey
Root: HKA; Subkey: "Software\Classes\{#MagnetProgId}"; ValueType: string; ValueName: "URL Protocol"; ValueData: ""
Root: HKA; Subkey: "Software\Classes\{#MagnetProgId}\DefaultIcon"; ValueType: string; ValueName: ""; ValueData: "{app}\{#MyAppExeName},0"
Root: HKA; Subkey: "Software\Classes\{#MagnetProgId}\shell\open\command"; ValueType: string; ValueName: ""; ValueData: """{app}\{#MyAppExeName}"" ""%1"""
; No uninsdeletekey here: another program may take the key over later. RemoveMagnetScheme
; deletes it on uninstall only while its command is still Ondine's.
Root: HKA; Subkey: "Software\Classes\magnet"; ValueType: string; ValueName: ""; ValueData: "URL:{cm:MagnetLinkType}"; Check: MagnetSchemeIsFree
Root: HKA; Subkey: "Software\Classes\magnet"; ValueType: string; ValueName: "URL Protocol"; ValueData: ""; Check: MagnetSchemeIsFree
Root: HKA; Subkey: "Software\Classes\magnet\DefaultIcon"; ValueType: string; ValueName: ""; ValueData: "{app}\{#MyAppExeName},0"; Check: MagnetSchemeIsFree
Root: HKA; Subkey: "Software\Classes\magnet\shell\open\command"; ValueType: string; ValueName: ""; ValueData: """{app}\{#MyAppExeName}"" ""%1"""; Check: MagnetSchemeIsFree
Root: HKA; Subkey: "Software\Classes\Applications\{#MyAppExeName}"; ValueType: string; ValueName: "FriendlyAppName"; ValueData: "{#MyAppName}"; Flags: uninsdeletekey
Root: HKA; Subkey: "Software\Classes\Applications\{#MyAppExeName}\SupportedTypes"; ValueType: string; ValueName: ".torrent"; ValueData: ""
Root: HKA; Subkey: "Software\Classes\Applications\{#MyAppExeName}\shell\open\command"; ValueType: string; ValueName: ""; ValueData: """{app}\{#MyAppExeName}"" ""%1"""
Root: HKA; Subkey: "{#CompanyKey}"; Flags: uninsdeletekeyifempty
Root: HKA; Subkey: "{#AppKey}"; Flags: uninsdeletekeyifempty
Root: HKA; Subkey: "{#CapabilitiesKey}"; ValueType: string; ValueName: "ApplicationName"; ValueData: "{#MyAppName}"; Flags: uninsdeletekey
Root: HKA; Subkey: "{#CapabilitiesKey}"; ValueType: string; ValueName: "ApplicationDescription"; ValueData: "{cm:AppDescription}"
Root: HKA; Subkey: "{#CapabilitiesKey}"; ValueType: string; ValueName: "ApplicationIcon"; ValueData: "{app}\{#MyAppExeName},0"
Root: HKA; Subkey: "{#CapabilitiesKey}\FileAssociations"; ValueType: string; ValueName: ".torrent"; ValueData: "{#TorrentProgId}"
Root: HKA; Subkey: "{#CapabilitiesKey}\URLAssociations"; ValueType: string; ValueName: "magnet"; ValueData: "{#MagnetProgId}"
Root: HKA; Subkey: "Software\RegisteredApplications"; ValueType: string; ValueName: "{#RegisteredAppName}"; ValueData: "{#CapabilitiesKey}"; Flags: uninsdeletevalue

; Start with Windows: the value AutostartService writes. Setup never creates it (ValueType none,
; dontcreatekey); the uninstaller removes it, so Windows doesn't look for a program that's gone.
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: none; ValueName: "Ondine"; Flags: uninsdeletevalue dontcreatekey

[Run]
Filename: "{app}\{#MyAppExeName}"; Description: "{cm:LaunchProgram,{#StringChange(MyAppName, '&', '&&')}}"; Flags: nowait postinstall skipifsilent

#include "CodeDependencies.iss"

[Code]
const
  MagnetKey = 'Software\Classes\magnet';
  MagnetCommandKey = 'Software\Classes\magnet\shell\open\command';

var
  MagnetChecked: Boolean;
  MagnetFree: Boolean;

// True when a magnet: open command is Ondine's: an earlier Ondine wrote it, maybe from another
// folder.
function IsOndineCommand(const Command: String): Boolean;
begin
  Result := Pos(Lowercase('\{#MyAppExeName}"'), Lowercase(Command)) > 0;
end;

// [Registry] Check: write the magnet key only when no program handles magnet links yet, or when
// Ondine is the one that does. Decided once, before the first entry writes anything. HKCR is what
// Windows reads: the machine's classes with the user's own on top.
function MagnetSchemeIsFree: Boolean;
var
  Command: String;
begin
  if not MagnetChecked then begin
    MagnetFree := not RegQueryStringValue(HKCR, 'magnet\shell\open\command', '', Command)
      or (Trim(Command) = '') or IsOndineCommand(Command);
    MagnetChecked := True;
  end;

  Result := MagnetFree;
end;

// Deletes the magnet key Setup wrote, unless another program has taken it over since.
procedure RemoveMagnetScheme;
var
  Command: String;
begin
  if RegQueryStringValue(HKA, MagnetCommandKey, '', Command) and IsOndineCommand(Command) then
    RegDeleteKeyIncludingSubkeys(HKA, MagnetKey);
end;

function InitializeSetup: Boolean;
begin
  // Force x64 dependencies since Ondine is 64-bit only
  Dependency_ForceX86 := False;

  // The base .NET 10 Runtime: Ondine uses neither WinForms nor WPF, so not the Desktop Runtime.
  Dependency_AddDotNet100;

  Result := True;
end;

// With the Ready to Install page off, Select Additional Tasks (always shown: the desktop icon
// task is there) is the last page before installing, so its button says Install. Inno Setup
// sets every other page's caption itself before calling this.
procedure CurPageChanged(CurPageID: Integer);
begin
  if CurPageID = wpSelectTasks then
    WizardForm.NextButton.Caption := SetupMessage(msgButtonInstall);
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  UserDataPath: String;
begin
  if CurUninstallStep = usUninstall then
    RemoveMagnetScheme;

  if CurUninstallStep = usPostUninstall then begin
    // Settings, the torrent list, MonoTorrent's cache and the logs (App.DataFolder, roaming).
    // A silent uninstall (winget) keeps them: SuppressibleMsgBox answers No without asking.
    // {userappdata} is the folder of the account the uninstaller runs as. When a standard user
    // uninstalls with an administrator's password, that is the administrator: the question is
    // not asked and the user's own folder stays. Inno Setup offers no way to reach the original
    // user here (ExecAsOriginalUser does not work at uninstall time).
    UserDataPath := ExpandConstant('{userappdata}\{#MyAppCompany}\{#MyAppFolderName}');
    if DirExists(UserDataPath) then begin
      if SuppressibleMsgBox(CustomMessage('RemoveUserData'),
                            mbConfirmation, MB_YESNO or MB_DEFBUTTON2, IDNO) = IDYES then begin
        DelTree(UserDataPath, True, True, True);
        // Removes the Oire folder only when no other Oire application still uses it
        RemoveDir(ExpandConstant('{userappdata}\{#MyAppCompany}'));
      end;
    end;
  end;
end;
