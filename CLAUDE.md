# Ondine — Repo Conventions

Ondine is a deliberately simple, accessible BitTorrent client for Windows with a VPN kill switch:
paste a magnet link or open a `.torrent` file, it downloads, shows seeds and peers, then seeds.
No streaming, no media playback, no search. .NET 10, Windows x64 only. The interface is built
with [wxKit](https://github.com/trypsynth/wxkit) (.NET bindings to wxWidgets), the engine is
[MonoTorrent](https://github.com/alanmcgovern/monotorrent). Apache 2.0.

The implementation plan is `docs/plans/001-ondine-v1.md`. Its Context section (wxKit and
MonoTorrent facts, decisions already made) is binding; read it before changing anything it
covers. The house conventions follow Oire's other .NET apps,
[PlanCake](https://github.com/Oire/plan-cake) and [SIC!](https://github.com/Oire/sic).

## Accessibility is load-bearing

The primary maintainer is blind and uses JAWS. This is not a "nice to have": it drives every
UI decision. The target is WCAG 2.2 AA, read through WCAG2ICT, with JAWS and NVDA.

- **Labels:** every input control gets a visible `StaticText` label created **immediately
  before** it; wxKit takes a control's accessible name from the `StaticText` created just before
  it. The one exception is lists: screen readers don't take a list's (`ListView`'s) name from a
  preceding label, so every list also sets `Window.AccessibleName` to the label's words.
  Keep the visible label as well.
- **Keyboard alternatives:** every mouse interaction (drag and drop, double-click, context
  menu, the tray icon) has a keyboard equivalent. No exceptions.
- **Confirmations close with Escape, meaning No.** Every yes-or-no question is a
  `MessageDialog` whose style includes `Cancel`, so Escape returns the Cancel id. Custom button
  labels go through `YesLabel`, `NoLabel`, `OkLabel` and `CancelLabel` (shown as a native task dialog
  on Windows). wxKit offers no command links, "Don't ask again" checkbox or expandable details,
  so Ondine doesn't use them.
- **Announcements:**
  - In-window feedback on the user's own actions goes through the window's `Announcer`
    (`IAnnouncer`, over its `LiveRegion`), so tests can read `LastMessage`. The priority defaults
    to High, so every call passes `AnnouncementPriority.Medium` explicitly unless it means High.
    `LiveRegion.Announce` returns false when no UI Automation client is listening; that's not an
    error.
  - Windows toasts (`NotificationMessage`) for background events (finished, VPN lost, VPN
    back, errors), each with Ondine's own sound.
  - No Prism or Refractor in v1.
- **Messages** announced or shown are short sentences in plain language.
- **Test with a screen reader** before declaring a UI task done; `AccessibilityInfo.Of(window)`
  (role, name and state from MSAA, shipped in the wxKit package) covers what tests can check.

## Localization — wxKit gettext

- Every string the user sees goes through `_()` from the start. Import
  `using static WxKit.Gettext;` and mark strings with `_`, plurals `_n`, context `_p`, both `_pn`.
- `Engine/` and `KillSwitch/` don't reference wxKit, so their user-visible strings use
  `using static Oire.Ondine.Engine.EngineText;`: its `_` is found by the extractor, and `Program`
  hands it wxKit's lookup at startup. Until then, and in tests, it returns English;
  `InterfaceLanguageScope` resets it. `EngineText.Size` writes sizes for those strings.
- The gettext domain is `App.Name` (`Ondine`) everywhere; the project sets
  `<WxKitTranslationDomain>Ondine</WxKitTranslationDomain>`, because wxKit's default is the
  assembly name, `ondine`.
- Catalogs live at `src/Ondine/locale/<code>/Ondine.po`, declared as
  `<WxKitCatalog Include="locale/<code>/Ondine.po" Language="<code>" />`; the build compiles them
  with `msgfmt` and embeds them. `dotnet build -t:WxKitExtract` writes the template, `Ondine.pot`.
  `.mo` files are build output and gitignored.
- **No fuzzy entries.** wxKit silently leaves a fuzzy entry out of the build, so the app shows
  English while looking translated. `locale/scripts/Check-Catalogs.ps1` rejects them, in CI too.
- The WXKIT1001–1005 catalog warnings (accelerators and shortcuts lost or added in a
  translation) are errors here, through `MSBuildTreatWarningsAsErrors`.
- **Menu mnemonics are unique per menu level in every catalog**, and so are the mnemonics of
  each window and tab, wxWidgets' stock Apply button included ("Ü&bernehmen" in German).
  `MnemonicTests` checks them all in every language.
- An entry left untranslated can still come out translated: `_` looks in wxWidgets' own catalog
  too, so French showed "&Size:" as wxWidgets' "&Taille :". Such a string counts in the mnemonic
  checks; when it collides, translate the entry. It works the other way too: wxWidgets' stock
  Cancel button reads Ondine's own "Cancel" entry, so it is Hebrew in Hebrew while OK stays English.
- Every catalog is translated in full (TranslationCatalogTests rejects an empty entry). The
  fixed terms of each language are in docs/glossaries/<code>.json; follow them.
- `Utils/InterfaceLanguage.Apply(setting)` puts the interface in a language, before any window
  is created: the catalogs (what `Translations.Use(App.Name, language)` does, but read from
  `ondine.dll` rather than the entry assembly, so tests load them too), then
  `Application.LayoutDirection`, then the four `CultureInfo` cultures. Never call
  `Translations.Use` directly. `Translations.Current.IsLoaded(App.Name)` says whether a catalog
  was found. For "System", the loaded catalog's `Language` header says which language won;
  `GetBestTranslation` leaves English out and would name the next preferred language.
- **Right to left:** open windows keep their direction until they're rebuilt.
- wxWidgets has no Hebrew catalog of its own, so its stock text (button labels) stays English in
  Hebrew. Hebrew mnemonics are Hebrew letters; Hebrew sizes and speeds keep KB, MB and KB/s in
  Latin letters after a left-to-right mark, so the number comes first.
- **Changing the language** applies at once: the main window is rebuilt (as SIC!'s
  `MainWindow.ApplyLocalization` re-translates its window).
- `UILocale` can't be set to a language, so number and date formats follow .NET's
  `CultureInfo`, which Ondine sets itself.
- **Status words** match Ondine Web: Fetching details, Checking, Queued, Downloading, Seeding,
  Paused, Error, plus the desktop's own Paused (metered network) and Blocked by VPN.
- **Units:** sizes and speeds are 1024-based and written KB, MB, GB and KB/s, as Windows
  Explorer writes them.
- Languages: English, Russian, Ukrainian, French, Hebrew (right to left) and German, the same
  list as `<SatelliteResourceLanguages>` in the `.csproj`.

## Threading

- Every wxKit member must be called on the GUI thread, or it throws.
- `Application.Post(Action)` marshals work onto the GUI thread from any thread; `await` resumes
  there, because `Application.Run` installs a `SynchronizationContext`.
- The engine and the kill switch raise their events on thread-pool threads, so **every `Ui/`
  handler of an `Engine/` or `KillSwitch/` event goes through `Application.Post`** before
  touching any wxKit object.

## Layering

One app project, `src/Ondine/`, and one test project, `tests/Ondine.Tests/`, layered by folder.
There is no separate core library project; don't split into more projects for organization's
sake.

- `Engine/` and `KillSwitch/` never reference wxKit, and never reference
  `Services/Configuration`.
- `Engine/` defines its own option records (`EngineOptions`, `SeedingGoal`); `Program` and the
  Settings dialog map `AppSettings` onto them (`SettingsMapper`).
- `Ui/` never touches MonoTorrent types; it only uses `Engine/`'s own records and methods.
- This keeps a WinForms fallback a `Ui/`-only rewrite.
- **Ondine decides what runs.** MonoTorrent has no queue: one pure planner (`RunPlanner`)
  takes every torrent's holds and the active-torrent limits and returns which torrents run and
  which are Queued. Every change re-runs it.

## The kill switch

- With the kill switch on, every socket the engine opens (listener, outgoing peers, DHT, HTTP
  and UDP trackers, web seeds) is bound to the chosen adapter's address. Every new socket path
  goes through `Engine/Binding`, and the address is decided **at call time**, inside the
  creator, never when the engine is built: MonoTorrent's `Factories` are fixed when the
  `ClientEngine` is built.
- Stop first, and fail closed: the engine never starts without the adapter, and stops before
  anything else happens when the address disappears or changes. `StopForBlockAsync` sets
  `BindAddress` to Blocked before anything else, and a failed rebind leaves it Blocked.
- **Every change of `BindAddress` swaps the HTTP handlers** (`HttpHandlerHolder`): fresh ones
  bound to the new address, the old ones disposed, so no pooled connection outlives its address.
  MonoTorrent disposes its `HttpClient` after every request, so clients are built with
  `disposeHandler: false` and the holder owns the handlers.
- MonoTorrent's own `http`/`https` tracker creators call `Factories.Default`'s HTTP client
  creator, not the one `WithHttpClientCreator` set, so `EngineBuilder` registers its own; UDP
  trackers use `BoundUdpTrackerConnection`, Ondine's copy of MonoTorrent's (MIT).
- **Task 3's tests stay.** `BindingTests` (loopback servers that record each connection's
  source address, and a socket bound to 127.0.0.1 failing to reach the machine's own LAN
  address) are the proof that the kill switch works; never weaken or delete them, and a new
  socket path gets its test there. `docs/leak-testing.md` is the manual check on real VPNs.
- UPnP, NAT-PMP and local peer discovery are always off in v1, whatever the kill switch
  setting: both settings are false and their creators are registered as no-ops.
- DNS lookups (trackers, DHT bootstrap) go through the system resolver and aren't bound; the
  manual and `docs/leak-testing.md` say so.

## Code style

`.editorconfig` is authoritative and `dotnet format Ondine.slnx --verify-no-changes` runs in CI;
run `dotnet format Ondine.slnx` before pushing.

- File-scoped namespaces; namespaces follow folder names under `Oire.Ondine`.
- Opening brace on the same line; `catch` / `else` / `finally` on the same line as the closing
  brace.
- `public class Foo: Bar`: no space before the colon, one after.
- Four-space indent, LF line endings everywhere (Ondine has no batch files), 120-column soft
  limit.
- `TreatWarningsAsErrors` and `MSBuildTreatWarningsAsErrors`, analyzers at `latest`. The only
  exceptions are NuGet security advisories (NU1901–NU1904), which stay visible warnings so an
  advisory on a dependency of the alpha MonoTorrent pin doesn't block the build. Suppress
  anything else with a targeted `NoWarn` and a comment explaining why, never by lowering the bar
  globally.
- **One type per file, strictly:** every class, record, interface and enum has its own file
  named after it, nested result enums included.
- **Naming:** classes that do work end in `-er`/`-or` (`InputParser`, `SettingsMapper`) or in
  `Service` (`SettingsService`, `KillSwitchService`); records and enums are plain nouns. The
  exceptions are windows and dialogs, named after what they are (`MainWindow`, `ColumnsDialog`),
  and small static helpers named after their subject (`Formatting`, `TorrentActions`). No type
  is named like its namespace (a `Settings` class in a `Settings` folder), which C# can't
  resolve.
- `Utils/Constants/App.cs` is named `App`, not `Application`, on purpose: it would shadow
  `WxKit.Application` in every file that imports the namespace. Import it as
  `using App = Oire.Ondine.Utils.Constants.App;`.

## Layout without a designer

- Sizers only (`BoxSizer`, `FlexGridSizer`, `StdDialogButtonSizer`), never pixel positions or
  fixed control sizes. Spacing comes from `FromDip` or `ConvertDialogToPixels`, so it scales with
  the DPI.
- Labels sit before their fields; dialog buttons go in a `StdDialogButtonSizer`.
- The Settings dialog follows wxKit's `samples/Settings/SettingsDialog.cs`: a `Dialog` with a
  `Notebook` and OK, Cancel and Apply. Changes apply on OK or Apply, never on the fly.
- **Every window is in `tests/Ondine.Tests/Ui/WindowCatalog.cs`**, built over fakes with sample
  torrents, each tab of a window with tabs as an entry of its own. A reflection test in
  `MnemonicTests` fails when a `Frame` or `Dialog` subclass is missing from it, and another when a
  tab is. Through the catalog, every window is checked for mnemonics (every language), labels,
  direction (English and Hebrew) and layout (English, German and Hebrew).
- **The layout check** (`LayoutInspector`) shows each window at the size it opens at and walks
  its visible controls (a notebook's chosen tab only). It fails on two sibling controls that
  overlap by more than a pixel, a control reaching outside its parent's client area (a frame's
  status bar may sit below it), a label, button or check box smaller than its `BestSize` (its
  text is cut), and a control with no width or height. Fix the window, with sizers, rather than
  the check.
- **Screenshots:** `dotnet test --project tests/Ondine.Tests -- --filter-trait "Category=Screenshots"`
  writes every catalog window to `artifacts/screenshots/<en|he>/<entry>.png` (gitignored). The
  change that adds or alters a window runs it and looks at both languages before it's done:
  alignment, spacing, nothing crowded or cut off. Windows draws each window itself
  (`PrintWindow`, in `WindowCapture`), so other windows on the screen stay out of the pictures.

## wxKit facts that shape the code

- **The list** is a `ListView` with `ListCtrlStyle.Report | ListCtrlStyle.Virtual`, fed from
  Ondine's own ordered list through `OnGetItemText`: `SortItems` isn't bound.
  wxWidgets raises `ItemActivated` on Enter and Space, only while a row is selected, and on
  double-click, so `TorrentListView` takes Enter itself and raises `RowOpened` (Details opens for
  the focused row), drops the Space one (Space only selects), and passes the double-click on.
- **The global hotkey** is registered on a hidden message-only window of Ondine's own, written
  when wxKit had no hotkey event; 0.2 raises `Window.HotKeyPressed`, which Ondine doesn't use yet.
- **Sounds:** WAV files play through `winmm`'s `PlaySound` (P/Invoke, asynchronous), written
  before wxKit 0.2 added `Sound`.
- **Read-only text fields:** wxWidgets leaves a read-only single-line `TextCtrl` out of the Tab
  order on Windows. Every one Ondine shows calls `EnableFocusFromKeyboard()`, so the keyboard and
  screen readers reach it; `KeyboardFocusTests` checks every window.
- **Toasts** need the installer's Start-menu shortcut, where Windows finds the AppUserModelID, and
  `NotificationMessage.MswUseToasts(shortcutPath, appId)` once. wxWidgets creates a missing shortcut,
  pointing at the running exe, if its folder exists, but refuses one that exists unless it reads the
  same ID in it, and it can't read the ID as Inno Setup writes it (`VT_BSTR`;
  https://github.com/wxWidgets/wxWidgets/issues/27619). So `ToastPresenter.UseToasts` gives it the
  **absolute** path of a missing file in the data folder and deletes what it makes. When a wxKit
  release carries the fix, `ToastPresenterTests` says so: pass the installer's shortcut itself again.
- **Tray:** Ondine doesn't use wxKit's `TaskBarIcon`, whose icon ignores the keyboard
  (`NIN_KEYSELECT`, `WM_CONTEXTMENU`; wxWidgets issue #16195). `Services/NotifyIconService` puts
  Ondine's own icon in the tray through `Shell_NotifyIcon` with `NOTIFYICON_VERSION_4`, on a
  hidden top-level window (a message-only one gets no `TaskbarCreated` broadcast), and shows a
  native popup menu (`WindowsTrayShell`). Dispose of it so `NIM_DELETE` runs; `Program` also
  takes it out on a crash.
- **Single instance:** `SingleInstance.Claim(name, args)` returns null when another copy took
  the arguments; `MessageReceived` delivers them on the GUI thread.
- **The exe's icon:** the AOT publish merges wxWidgets' resources into `ondine.exe`, and its named
  icons (`WXICON_AAA` and others) come before `ApplicationIcon`'s numbered one, so Explorer showed
  wxWidgets' icon. `src/Ondine/AppIconFirst.targets` adds a copy of Ondine's icon group named
  `AAAA`, wxWidgets' own convention, after wxKit's merge; remove it once wxKit does that itself
  (https://github.com/trypsynth/wxkit/pull/68).

## Dependencies

- `WxKit` is pinned to `0.2.0-preview.7` and `MonoTorrent` to `3.9.0-alpha.unstable.rev0000` (read its
  source at tag `release-v3.9.0-alpha-0000`). Moving either is a deliberate change, never a
  floating version. When moving MonoTorrent, check:
  - the settings API (`EngineSettingsBuilder`; on master the settings are records) and
    `DhtEndPoint` (on master DHT moves onto a shared UDP socket);
  - the copy of its UDP tracker connection in `Engine/Binding`, and whether its `http`/`https`
    tracker creators still ignore `WithHttpClientCreator`;
  - `TorrentService.StopLockedAsync`, which works around two stop races (a busy fast-resume
    file, and a finishing start that undoes a stop): see whether the new version still has them;
  - `Engine/FileCreatingPieceWriter`, which works around `DiskWriter`'s race when it makes a
    sparse file, and does the preallocation itself because `DiskWriter` makes every data file
    sparse: check the new version for both;
  - then run `BindingTests`, `StatusMapperTests` (every `TorrentState` value mapped) and the
    loopback download tests, and the leak test in `docs/leak-testing.md`;
  - then publish (Native AOT) and check that it raises no new trim or AOT warning, and that
    `src/Ondine/ILLink.Substitutions.xml` (Mono.Nat's one warning) still names a real method.
- `ondine.exe` is published with **Native AOT** (`PublishAot`, as SIC! ships): one native exe with
  the .NET runtime and wxWidgets linked in, so Setup installs no .NET runtime and there is no
  `wxkitnative.dll`. `SelfContained` stays unset, so a build is framework-dependent and the tests
  can reference it. Publishing needs the MSVC linker (Visual Studio's "Desktop development with
  C++"); `Build-Installer.ps1` puts `vswhere.exe` on `PATH`, without which the link fails. Code
  stays trim- and AOT-safe: no reflection over Ondine's own types, JSON only through the source
  generated contexts (`SettingsJsonContext`, `TorrentStorageJsonContext`); the analyzers are on in
  every build, and their warnings are errors.
- A file that has to sit beside `ondine.exe` is copied to the output by `Ondine.csproj` and listed
  in both `$ShippedItems` (`installer/Build-Installer.ps1`) and `[Files]` (`installer/ondine.iss`).
  `InstallerTests` checks the two lists match, and the script refuses publish items it doesn't
  know. A new runtime package gets its license in `THIRD-PARTY-NOTICES.txt`;
  `ThirdPartyNoticesTests` checks every one is there.
- `NetSparkleUpdater.SparkleUpdater` is pinned to `3.1.0`, its core only: no UI package.

## Updates

- `Services/UpdateService` checks `App.AppcastUrl` with NetSparkle in `SecurityMode.Strict`: the appcast and every
  installer must carry an Ed25519 signature made with the key whose public half is `App.UpdatePublicKey`. Its own
  configuration is in memory (`DefaultConfiguration`), so nothing goes to the registry. `Ui/UpdateDialog` shows
  what it finds; once the installer's script has started (it waits for Ondine's process to end), the main window
  exits through `Exit()`, which saves `torrents.json`. Never kill the process.
- The key pair lives in `keys/` (gitignored): **never commit `keys/NetSparkle_Ed25519.priv`**. The key in
  `App.UpdatePublicKey` is the release key, and it never changes: installed copies accept only updates signed
  with it. The private key is backed up off the machine; losing it strands every installed copy. The pair was
  made with `dotnet tool install --global NetSparkleUpdater.Tools.AppCastGenerator` and
  `netsparkle-generate-appcast --generate-keys --key-path keys`; on another machine, restore it into `keys/`
  from the backup instead of making a new one.
- `installer/Build-Installer.ps1 -Appcast` writes `appcast.xml` and its signature to `installer/Output/`, with the
  release notes from `changelogs/<version>.md`; it refuses a key that isn't `App.UpdatePublicKey`. `-Deploy`
  uploads the installer and the appcast over SCP to the host in `installer/deploy.json` (gitignored; copy
  `deploy.example.json`).
- Tests never reach the real host: `UpdateServiceTests` sign a local appcast and a fake installer with a key pair
  made for the test, and swap the installer's script for a command that does nothing.

## Releasing

By hand on the maintainer's machine; CI never builds a release. The installer needs
[Inno Setup 6](https://jrsoftware.org/isinfo.php) and the MSVC linker (for the AOT publish), signing needs the Azure
Artifact Signing client tools and `installer/signing.json` (gitignored; copy `signing.example.json`), and `-Deploy`
needs `installer/deploy.json` (gitignored; copy `deploy.example.json`).

**Before the first release:** make sure the update key's private half, `keys/NetSparkle_Ed25519.priv`, is backed
up off the machine (losing it strands every installed copy). The first cycle needs no opening tag:
`next-version` in `GitVersion.yml` stands in for `v1.0.0`.

1. On `master`, with every change for the release merged: `dotnet build -t:WxKitUpdateCatalogs` from
   `src/Ondine`, translate anything new in all five catalogs (no fuzzy entries), and check that the six manuals
   in `src/Ondine/help/` still match the interface. Run `docs/leak-testing.md` when the release touches
   `Engine/`, `Engine/Binding/` or `KillSwitch/`, or moves MonoTorrent. Write `changelogs/<X.Y.Z>.md` (the
   Update available dialog's notes; `Build-Installer.ps1` takes a `<X.Y.Z.N>.md` first if there is one) and
   move the `[Unreleased]` entries of `CHANGELOG.md` under the version. Commit: the tree must be clean.
2. `./installer/Build-Installer.ps1 -Appcast` signs `ondine.exe`, the installer and its uninstaller, then
   writes `appcast.xml` and its Ed25519 signature; `-Deploy` implies `-Appcast` and uploads the installer, its
   signature and the appcast to ondine.oire.dev (build without `-Deploy` first to try the installer). The file
   names carry the version: `ondine-v1.0.0.7-setup.exe` comes from the commit at distance 7 from the cycle's
   start. The script refuses an unsigned release without `-NoSign` and a key that isn't `App.UpdatePublicKey`.
3. Tag that commit with the same four-part version and push the tag: `git tag -s v1.0.0.7 -m "Release 1.0.0.7"`,
   then `git push origin v1.0.0.7`. Tagging before step 2 also silences the script's warning. Add the version's
   link at the end of `CHANGELOG.md`, pointing at the tag.
4. Create the GitHub release from the tag with the installer from `installer/Output/`:
   `gh release create v1.0.0.7 installer/Output/ondine-v1.0.0.7-setup.exe --title "Ondine 1.0.0.7" --notes-file changelogs/1.0.0.md`.
5. Open the next cycle on the next commit, never on the release commit:
   `git tag -s v1.1.0 -m "Start development of version 1.1.0"`, then push it.

## Structure

- `src/Ondine/`: namespace `Oire.Ondine`, builds `ondine.exe`.
  - `Program.cs`: logging, the unhandled-exception handlers, `Application.Run`.
  - `Engine/`: `TorrentService` over MonoTorrent, Ondine's own records, `RunPlanner`.
    `Engine/Binding/` binds every socket to one address.
  - `KillSwitch/`: watching the VPN adapter.
  - `Services/`: settings (`Configuration/`), single instance, metered networks,
    notifications, sounds, the hotkey, updates.
  - `Ui/`: `MainWindow`, the torrent list, the dialogs, the tray icon.
  - `Utils/`: `Constants/` (`App`, `Logging`, `ExitCode`), languages, hotkeys.
  - `locale/`: `Ondine.pot`, `<code>/Ondine.po`, `scripts/`.
  - `sounds/`: one WAV per background event.
  - `help/`: the user manual, `help/<code>/manual.html`, and `help/logo.png`, the icon at 160 px, which
    opens each manual's heading (`alt=""`: the heading says the name) and is the wizard's small picture.
  - `ondine.ico`: the icon, eight sizes from 16 to 256 px. It goes into the exe (`ApplicationIcon`) and
    Setup (`SetupIconFile`), and is embedded for the window and the tray (`Ui/AppIcon`). Made from a
    PNG with SIC!'s Create Multi-size ICO (Application Icon preset); the PNG isn't in the repository.
- `tests/Ondine.Tests/`: namespace `Oire.Ondine.Tests`, folders mirroring `src/Ondine/`.
- `installer/`, `changelogs/`, `docs/`, and `Ondine.slnx` at the root. `docs/` holds the plans
  (`plans/`), the translation glossaries (`glossaries/`) and the kill switch's leak test
  (`leak-testing.md`).

## Data locations

`App.DataFolder` is always `%APPDATA%\Oire\Ondine`; there is no portable version. It holds
`settings.json`, `torrents.json`, `torrents\<id>.torrent` (copies of added `.torrent` files),
`cache\` (MonoTorrent's metadata and fast-resume data) and `logs\` (Serilog: `Ondine.log`,
`Ondine-short.log`, `errors.log`, `errors-short.log`, `analysis.json`; each rolls over at 10 MB
and keeps ten files). A Release build logs from Information up, a Debug build from Debug. The
logs are the first thing to read when a user reports a problem. `App.DataFolderFor` and
`App.SettingsFileFor` take the application data folder as an argument, so tests never touch the
real one.

## Error handling at startup

`Program.Main` returns an `ExitCode` and installs handlers for `AppDomain.UnhandledException`
and `TaskScheduler.UnobservedTaskException`: without them, an exception on a background thread
kills the process with nothing in the log. `Application.UnhandledException` (an exception from
an event handler on the GUI thread) is logged and marked `Handled`, so the event loop goes on.

Utility classes log and degrade; they don't show dialogs and don't call `Application.Exit`.
Deciding to stop is `Program`'s job.

The single-instance claim comes first, before logging, settings or the engine: a second copy
forwards its arguments (paths made full) and exits with `ExitCode.Success`, without touching
the first copy's files.

## Versioning

GitVersion owns every version number (`GitVersion.yml`). **Never write a `<Version>` literal
into a `.csproj`.** Every version has four parts, `X.Y.Z.N`:

- A three-part tag `vX.Y.Z` (annotated, "Start development of version X.Y.Z") **opens a
  development cycle**. Every commit after it builds as `X.Y.Z.N`, where `N` is the commit
  distance from that tag.
- The release commit gets a **four-part tag `vX.Y.Z.N`** with exactly the version that commit
  builds as. GitVersion doesn't count from a four-part tag; it only marks the commit.
- The next cycle's three-part tag goes on the next commit, never on the release commit itself:
  with two tags on one commit GitVersion takes the higher one.

CI checks out with `fetch-depth: 0` because a shallow clone has no tag history. Releases are
never built on CI.

The SDK is pinned by `global.json` (feature band, `rollForward: latestPatch`), and CI's
`setup-dotnet` reads the same file. Bump it deliberately: a new band can bring new analyzer
warnings, which are errors here.

## Tests

A single xunit.v3 project, `tests/Ondine.Tests`, with AwesomeAssertions, run on
Microsoft.Testing.Platform (`global.json`). It uses wxKit's GUI-thread entry point: a custom
`Program.cs` starts the xunit runner inside `Application.Run`, and `Gui.Run` runs a test body on
the GUI thread, giving up after 10 seconds.

- Code changes come with tests for the new and changed behavior, success and error paths.
  Interface changes still add `AccessibilityInfo` checks for the controls they create.
- **Tests that need the network or the engine** run on the runner's thread with their own
  timeout (a `CancellationToken`), never inside `Gui.Run`.
- **Test seams:** `Ui/` tests never drive the real engine or network. They use the small
  interfaces the engine side implements (`ITorrentService`, `IKillSwitchState`,
  `IKillSwitchControl`, `IMeteredState`, `IMeteredWatch`, `IAutostart`, `IHotkeyRegistrar`)
  with hand-written fakes.
- A test that can't pass until a later task is written anyway with `Skip = "Until Task N"`.
- Every modal dialog a window opens goes through its `ShowModalDialog` seam, and in `MainWindow`
  through `ShowModal(dialog)`, which also keeps a quiet update check from offering its update on
  top of it. Tests replace the seam; a direct `dialog.ShowModal()` blocks `Gui.Run`.
- The screenshot tests (trait `Category=Screenshots`) run only on request (see "Layout without
  a designer"): `dotnet test --project tests/Ondine.Tests -- --filter-not-trait "Category=Screenshots"`
  is the everyday command and CI's.
- A test that puts the interface in another language does it through
  `WindowCatalog.UseLanguage` or `InterfaceLanguage.Apply` inside an `InterfaceLanguageScope`,
  which brings English back for the next test.

## Validation

Before a change is done, these pass:

- `./src/Ondine/locale/scripts/Check-Catalogs.ps1` (once the catalogs exist)
- `dotnet build Ondine.slnx`
- `dotnet test --project tests/Ondine.Tests -- --filter-not-trait "Category=Screenshots"` (once
  the test project exists)
- `dotnet format Ondine.slnx --verify-no-changes`

The build needs GNU gettext's `msgfmt` on `PATH` (`winget install mlocati.GetText`). wxKit only
warns when it's missing, but MSBuild warnings are errors here, so a build without it fails
instead of silently shipping English only.

## Public repository

The repository is public. Committed files never name local paths, private repositories or
private tools. Refer to public repositories by their GitHub address.

## Keeping this file short

This file stays under about 40,000 characters. When it grows past that, each area's details move
to `docs/architecture/<area>.md`, and this file keeps a list of those files with one line each;
read an area's file before working on it.
