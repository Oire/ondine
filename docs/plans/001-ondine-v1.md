# Ondine v1: an accessible BitTorrent client with a VPN kill switch

## Overview

Ondine is a deliberately simple BitTorrent client for Windows, built to be fully accessible
(WCAG 2.2 AA, read through WCAG2ICT) with JAWS and NVDA. Version 1 does one thing: you paste a
magnet link or open a `.torrent` file, it downloads, shows seeds and peers, and then seeds. There
is no streaming, no media playback, and no search.

What sets it apart is the **VPN kill switch** for countries where rights holders monitor torrent
swarms (Germany's Abmahnung letters, France's Arcom warnings). The user picks a network adapter
(any VPN that appears as an adapter: WireGuard, AmneziaWG, OpenVPN, the VPN built into Windows,
Xray/sing-box/v2rayN/Hiddify in TUN mode, Outline). Every socket the engine opens is bound to that
adapter's address, so when the VPN drops, the address disappears and nothing can leave through the
normal connection. On top of that, Ondine watches the adapter and stops the engine the moment the
address goes or changes, and never starts the engine without it. The switch is off by default; a
first-run prompt offers it.

The repository is empty apart from this plan. The app follows Oire's house conventions from
`C:\repos\oire\winforms-template` (as `C:\repos\oire\plan-cake` and `C:\repos\oire\sic` do), except
that the interface is built with **wxKit** (.NET bindings to wxWidgets, `C:\repos\oire\wxkit`)
instead of WinForms, and the engine is **MonoTorrent**. Ondine is open source under Apache 2.0.
A sister project, Ondine Web (`C:\repos\oire\ondine-web`), has its own plan and shares no code.

## Done when

- [ ] Pressing Ctrl+V in the main window with a magnet link, or with `.torrent` files copied in Explorer, adds them; they download into the default folder and then seed, and the focus lands on the new row
- [ ] With the kill switch off (the default), torrents start downloading as soon as they are added, with no VPN configured
- [ ] Ctrl+O, dragging files onto the window, and opening a `.torrent` file or magnet link from outside (forwarded to the already running copy) all add torrents the same way
- [ ] The main list shows Name, Status, Progress, Size, Download speed, Upload speed, Seeds, Peers, Time left and Ratio, updates every second without moving the focus or re-sorting under the user, and JAWS reads the focused row
- [ ] Pause/resume (Ctrl+P), remove with or without files (Delete), Details (Enter on a row), and opening the download folder (Ctrl+E) work from the keyboard and from menus, and the user's own actions are announced through `LiveRegion`
- [ ] With the kill switch on, every socket (listener, outgoing peers, DHT, HTTP and UDP trackers, web seeds) is bound to the chosen adapter's address. Tests prove it two ways: loopback test servers record the source address of every TCP, HTTP and UDP connection the engine's connectors make, and a socket bound to 127.0.0.1 can't reach one of the machine's own non-loopback addresses, while an unbound socket can
- [ ] With the kill switch on, the engine never starts without the adapter and stops before anything else happens when the adapter's address disappears or changes. Torrents paused by a block resume by themselves only when automatic resume is on. Resume is refused while blocked, with the announcement "Blocked by VPN"
- [ ] UPnP, NAT-PMP and local peer discovery are always off in v1, whatever the kill switch setting
- [ ] Ratio and seeding time survive a restart, and restarting doesn't announce "finished" for torrents that were already seeding
- [ ] Finished downloads, VPN lost, VPN back and errors raise Windows toasts (tray notifications in portable mode); each event can be turned off in Settings
- [ ] Settings (General, Connection, VPN protection, Notifications) are saved to `%APPDATA%\Oire\Ondine\settings.json` and survive a missing or damaged file
- [ ] The interface is available in English, Russian, Ukrainian, French, Hebrew and German, and a test proves the embedded catalogs load. Hebrew lays out right to left, and no catalog has fuzzy entries or duplicate menu mnemonics
- [ ] The Inno Setup installer registers `.torrent` files and `magnet:` links, creates the Start-menu shortcut toasts need, and builds a portable zip
- [ ] all validation commands pass

## Validation commands

- translations: `./src/Ondine/locale/scripts/Check-Catalogs.ps1` (fails on fuzzy entries; the build embeds catalogs itself)
- build: `dotnet build Ondine.slnx`
- test: `dotnet test --project tests/Ondine.Tests`
- format check: `dotnet format Ondine.slnx --verify-no-changes`

The commands apply from the task that creates what they need:
- build and format check, from Task 1;
- test, from Task 2;
- translations, from Task 9.

The CI workflow gains each step in the same task.

The build needs GNU gettext's `msgfmt` on `PATH` (`winget install mlocati.GetText`). wxKit only
warns when it is missing, but this project treats MSBuild warnings as errors, so a build without it
fails instead of silently shipping English only.

## Context

### Reference repositories

- **House template:** `C:\repos\oire\winforms-template`. There's no generator; files are copied and renamed by hand. Its README's "Starting a new application from it" lists what to rename.
- **The most current descendant:** `C:\repos\oire\plan-cake`, which has CI, `global.json`, installer, help and changelogs.
- **wxKit:** `C:\repos\oire\wxkit`, version 0.1.1. The app template is `src/WxKit.Templates/templates/app-csharp/`. The docs to read are `docs/getting-started.md` and `docs/translating.md`, and the public API surface is listed in `tests/WxKit.Tests/PublicApi.txt`.
- **MonoTorrent:** https://github.com/alanmcgovern/monotorrent, pinned to NuGet `MonoTorrent` **3.9.0-alpha.unstable.rev0000** (an exact version, targeting net8.0). Read the source at tag `release-v3.9.0-alpha-0000`, not master: master has since turned the settings into records and moved DHT onto a shared UDP socket.

### Patterns to follow (file that shows each)

- **Project file properties:** `C:\repos\oire\plan-cake\src\PlanCake\PlanCake.csproj` for GitVersion, `SatelliteResourceLanguages` and `TreatWarningsAsErrors`; `C:\repos\oire\wxkit\src\WxKit.Templates\templates\app-csharp\WxKitApp.csproj` for what wxKit needs.
- **App constants, logging, exit codes and unhandled-exception handlers:**
  - `C:\repos\oire\winforms-template\src\WinFormsTemplate\Utils\Constants\App.cs`, `Utils\Constants\Logging.cs` (constants) and `Utils\Constants\ExitCode.cs`.
  - `Program.cs`, where the Serilog setup and the handlers live.
- **JSON settings with a test-friendly path:** `C:\repos\oire\sic\src\Sic\Utils\ConfigSerializer.cs` and `Models\AppConfig.cs`, for System.Text.Json. Add an `OverrideFilePath` hook the way `C:\repos\oire\plan-cake\src\PlanCake\Utils\Config.cs` does.
- **Ctrl+V with text or files:** `C:\repos\oire\sic\src\Sic\MainWindow.cs`, around line 1368 (`Clipboard.ContainsFileDropList`). Ondine's equivalent uses wxKit's `Clipboard.HasFiles`/`GetFiles`/`GetText`.
- **CI workflow:** `C:\repos\oire\plan-cake\.github\workflows\dotnet.yml`, which pins gettext by SHA-256 and runs format, build and test.
- **Translation tests:** `C:\repos\oire\sic\tests\Sic.Tests\TranslationCatalogTests.cs` and `PoCatalog.cs`, which reject fuzzy entries.
- **Checking that every window is covered:** `C:\repos\oire\plan-cake\tests\PlanCake.Tests\MnemonicTests.cs` and `TextDirectionTests.cs`. Each keeps a hand-written list of forms, and a reflection test fails when a window type is missing from it.
- **Third-party notices:** plan-cake's `THIRD-PARTY-NOTICES.txt` and `ThirdPartyNoticesTests`.
- **wxKit's GUI test harness:**
  - `C:\repos\oire\wxkit\tests\WxKit.Tests\Program.cs`: a custom entry point that starts the xunit.v3 runner inside `Application.Run`.
  - `Gui.cs` (10-second timeout per GUI body), `Msaa.cs` and `xunit.runner.json` in the same folder.
  - `C:\repos\oire\wxkit\global.json`, which selects Microsoft.Testing.Platform.
- **The Settings dialog:** `C:\repos\oire\wxkit\samples\Settings\SettingsDialog.cs`, a `Dialog` with a `Notebook` and a `StdDialogButtonSizer`.
- **Installer:**
  - `C:\repos\oire\plan-cake\installer\`: `plancake.iss`, `Build-Installer.ps1`, `CodeDependencies.iss` and `Languages\Custom.<code>.isl`.
  - plan-cake's `InstallerTests`.
- **MonoTorrent's seed-and-leech test on loopback:** `src/Tests/Tests.MonoTorrent.IntegrationTests/IntegrationTests_RealPieceWriter.cs` in the MonoTorrent repository.

### wxKit facts the tasks rely on

- **Threading:**
  - Every member must be called on the GUI thread, or it throws.
  - `Application.Post(Action)` marshals work onto it from any thread. `await` resumes there because `Application.Run` installs a `SynchronizationContext`.
  - The engine and the kill switch raise their events on thread-pool threads, so every `Ui/` subscriber goes through `Application.Post`.
- **The list:** `ListView` with `ListCtrlStyle.Report | ListCtrlStyle.Virtual`, `SetItemCount`, and an override of `OnGetItemText(long item, long column)`.
  - **Not bound:** `GetItemData` and `SortItems`. That's why the list runs virtual, from Ondine's own ordered list.
  - **Naming:** a control gets its accessible name from the `StaticText` created just before it, or from `Window.SetAccessibleName(string)`.
  - **Activation:** `ItemActivated` fires on Enter and on double-click.
- **Dialogs:**
  - There's **no task dialog binding.** Use `MessageDialog` with `SetYesNoCancelLabels` or `SetOKCancelLabels`. A dialog whose style includes `Cancel` returns the Cancel id on Escape.
  - The Settings dialog follows the wxKit sample: a `Dialog` with a `Notebook`, and a `StdDialogButtonSizer` with OK, Cancel and Apply.
- **Tray:** `TaskBarIcon` with `SetIcon(bitmap, tooltip)` and its `Menu` property.
  - Dispose of it, or the app keeps running.
  - Its window handles only mouse messages, so reaching it by keyboard must be checked by hand.
- **Notifications:**
  - Toasts: `NotificationMessage`, after calling `NotificationMessage.MswUseToasts(shortcutPath, appId)` once. Toasts need a Start-menu shortcut that carries the AppUserModelID.
  - Without toasts, `NotificationMessage.UseTaskBarIcon(icon)` shows tray balloon notifications instead.
- **Announcements:** `LiveRegion.Announce(message, AnnouncementPriority)`. It returns false when no UI Automation client is listening.
- **Single instance:** `SingleInstance.Claim(name, args)` returns null when another copy took the arguments. `MessageReceived` delivers them on the GUI thread.
- **Clipboard and drops:**
  - The clipboard: `Clipboard.HasText`/`GetText` and `HasFiles`/`GetFiles`.
  - Dropped files: `Window.DragAcceptFiles(true)` plus the `DropFiles` event.
- **Translations:**
  - The domain defaults to the assembly name (`ondine`), so the project sets `<WxKitTranslationDomain>Ondine</WxKitTranslationDomain>`, and the code uses `App.Name` as the domain everywhere.
  - Import `using static WxKit.Gettext;` and mark strings with `_`, `_n`, `_p` and `_pn`.
  - Call `Translations.Use(App.Name, language)` before creating any windows. `Translations.Current.IsLoaded(domain)` reports whether a catalog was found.
  - `<WxKitCatalog Include="locale/<code>/Ondine.po" Language="<code>" />` keeps the Oire layout.
  - `dotnet build -t:WxKitExtract` writes the template catalog.
  - Fuzzy entries are silently left out of the build, not rejected, which is why Ondine has its own check. The WXKIT1001–1005 catalog warnings (accelerators and shortcuts lost or added) are errors here.
- **Right to left:** set `Application.LayoutDirection` after `Translations.Use` and before creating windows. Open windows keep their direction until they're rebuilt.
- **Testing screen reader output:** `AccessibilityInfo.Of(window)` returns the role, name and state from MSAA. It ships in the package and is meant for an app's own tests.
- **Upcoming breaking change:** wxKit 0.2 renames `MenuItem.Checked`/`Enabled` to `IsChecked`/`IsEnabled`, so expect small fixes when upgrading.

### MonoTorrent facts the tasks rely on (3.9.0 alpha)

- **Settings:** `EngineSettingsBuilder` → `ToSettings()`.
  - `ListenEndPoints` (an `IDictionary<string, IPEndPoint>` keyed `"ipv4"`/`"ipv6"`) for the TCP listener; leave out `"ipv6"` when there's no IPv6.
  - `DhtEndPoint` for DHT (null turns DHT off).
  - `AllowPortForwarding` and `AllowLocalPeerDiscovery`.
  - `ClientEngine.UpdateSettingsAsync` rebinds the listeners and leaves running torrents alone.
- **Factories:** `Factories` is immutable and fixed when the `ClientEngine` is built; each `WithXxx` returns a modified copy. Anything that depends on the current address has to be decided **at call time**, inside the creator, never when the engine is built.
  - **Outgoing peers:** `WithPeerConnectionCreator("ipv4", uri => new SocketPeerConnection(uri, boundConnector))`, and the same for `"ipv6"`, where the connector implements `ISocketConnector`. `WithSocketConnectorCreator` does **not** affect peer connections.
  - **HTTP trackers and web seeds:** `WithHttpClientCreator(family => new HttpClient(handler, disposeHandler: false))`. MonoTorrent disposes the client after every request, so the handler must not go with it.
  - **UDP trackers:** `UdpTrackerConnection` creates an unbound `UdpClient`, so Ondine registers its own copy of that class (MIT) through `WithTrackerCreator("udp", uri => new Tracker(new BoundUdpTrackerConnection(uri)))`.
  - **Removing a scheme:** passing null to `WithPeerConnectionCreator` or `WithTrackerCreator` restores the default instead of removing it. A creator that throws makes the engine treat the scheme as unknown.
  - **Port forwarding and local peer discovery:** v1 never uses them. Both settings are always false, and `WithPortForwarderCreator` and `WithLocalPeerDiscoveryCreator` are always registered with no-ops, so neither can start even by mistake.
- **Test helpers in the package:**
  - `TrackerServer` with `TrackerListenerFactory.CreateUdp(IPAddress.Loopback, port)`. Use UDP: an HTTP listener on 127.0.0.1 may need admin rights on Windows.
  - `TorrentCreator`.
- **Torrent data:**
  - State and progress: `TorrentManager.State`, `Progress`, `Error`.
  - Rates: `Monitor.DownloadRate`/`UploadRate`. Byte counts: `Monitor.DataBytesReceived`/`DataBytesSent` (this session only).
  - Connected seeds and peers: `Peers.Seeds`, `Peers.Leechs`.
  - Swarm totals from scrapes: `TrackerManager.Tiers[i]`.
  - The peer list: `GetPeersAsync()`.
  - State changes: `TorrentStateChanged` with `OldState`/`NewState`.
  - Files: `Torrent.Files` and per-file priorities, where `Priority.DoNotDownload` skips a file.
  - There's no ETA or ratio property; compute both.
- **DNS:** DHT bootstrap routers and tracker hostnames are resolved through the system resolver, so lookups aren't bound. The engine is stopped whenever the VPN is down, so this matters only while protected, and only if the VPN doesn't push its own DNS. The manual and the leak-test document say so.

### Decisions already made (do not revisit)

- **Project layout:** one app project, `src/Ondine/`, and one test project, `tests/Ondine.Tests/`, layered by folder. There is no separate core library project.
  - `Engine/` and `KillSwitch/` never reference wxKit, and never reference `Services/Settings`.
  - `Engine/` defines its own option records (`EngineOptions`, `SeedingGoal`); `Program` and the Settings dialog map `Settings` onto them.
  - `Ui/` never touches MonoTorrent types; it only uses `Engine/`'s own records and methods.
  - This keeps a WinForms fallback a `Ui/`-only rewrite.
- **Target:** `net10.0` with `RuntimeIdentifier` `win-x64`, Windows only in v1. Code that only exists on Windows (registry, `NetworkInterface` adapter types) is guarded by `OperatingSystem.IsWindows()` where the analyzer asks for it. Native AOT is off; it's unverified for MonoTorrent.
- **Tests:** a single xunit.v3 test project with AwesomeAssertions, using wxKit's GUI-thread entry point. Plain unit tests live there too.
- **Settings:** JSON (System.Text.Json with a source-generated context) at `%APPDATA%\Oire\Ondine\settings.json`, or `userdata\settings.json` next to the exe in portable mode.
- **Announcements:**
  - Windows toasts for background events, for everyone. Portable mode creates no Start-menu shortcut, so it uses tray balloon notifications instead.
  - `LiveRegion` for in-window feedback on the user's own actions.
  - No Prism or Refractor in v1.
- **Port forwarding:** UPnP, NAT-PMP and local peer discovery are always off in v1. Users without a VPN who want incoming connections forward the port in their router by hand and set the same port in Settings; the README and manual explain how.
- **Warnings:** every warning is an error except NuGet security advisories (NU1901–NU1904). They stay visible warnings so an advisory on a dependency of the alpha MonoTorrent pin doesn't block the build.
- **Out of scope for v1:**
  - Search, the SOCKS5 proxy mode, Refractor, streaming.
  - Automatic updates (NetSparkle has no wxKit interface).
  - The manual and Help → Manual (F1), which come with the manual.
  - macOS and Linux builds, which would need `SO_BINDTODEVICE`/`IP_BOUND_IF` binding.

## Development approach

- One task at a time; the validation commands that apply so far pass before the next task starts.
- Code changes come with tests for the new and changed behavior, success and error paths, unless the change is UI-only or the user said to skip tests. Interface tasks still add `AccessibilityInfo` checks for the controls they create.
- A test that cannot pass until a later task is still written now, marked with a comment naming that task.
- Keep backward compatibility unless the user asked for a breaking change. Nothing has shipped yet, so this binds from the first release on.
- When scope changes, update this plan: new tasks get a "➕" prefix, blockers a "⚠️" prefix.
- **Task 3 is a go/no-go gate.** If any kind of traffic in it can't be bound to the chosen address without forking MonoTorrent, stop, mark the task "⚠️", and ask the user before going on.
- **Threads:** every `Ui/` handler of an `Engine/` or `KillSwitch/` event marshals onto the GUI thread through `Application.Post` before touching any wxKit object.
- **Tests that need the network or the engine** run on the test runner's thread with their own timeout (a `CancellationToken`), never inside `Gui.Run`. `Gui.Run` gives up after 10 seconds.
- **Interface strings:**
  - Every string the user sees goes through `_()` from the start.
  - Messages announced or shown are short sentences in plain language.
  - Status words match the Ondine Web plan: Fetching details, Downloading, Seeding, Paused, Blocked by VPN, Error.
- **Labels:**
  - Every input control gets a visible `StaticText` label created immediately before it.
  - The torrent list also gets `SetAccessibleName`, because screen readers don't take a list's name from a preceding label.
- **Confirmations:** every yes-or-no question has a Cancel style, so Escape means No or Cancel.

## Implementation steps

### Task 1: Create the repository skeleton and an empty main window

#### Files
- Create: `.editorconfig`, `.gitattributes`, `.gitignore`, `GitVersion.yml`, `global.json`, `Ondine.slnx`, `LICENSE`, `README.md`, `CHANGELOG.md`, `CLAUDE.md`
- Create: `.github/workflows/dotnet.yml`, `.github/dependabot.yml`, `.github/release.yml`
- Create: `src/Ondine/Ondine.csproj`, `src/Ondine/Program.cs`, `src/Ondine/Ui/MainWindow.cs`
- Create: `src/Ondine/Utils/Constants/App.cs`, `src/Ondine/Utils/Constants/ExitCode.cs`, `src/Ondine/Utils/Constants/Logging.cs`

#### Steps
- [ ] Copy the UI-neutral files from `C:\repos\oire\plan-cake`, using plan-cake's versions where they differ from the template:
  - `.editorconfig`: drop the `[*.Designer.cs]` section; keep 4-space indentation.
  - `.gitattributes`, `.gitignore`, `GitVersion.yml`, `.github/dependabot.yml`, `.github/release.yml`.
  - `global.json`: plan-cake's SDK pin plus `"test": { "runner": "Microsoft.Testing.Platform" }`.
  - `LICENSE`: Apache 2.0, copyright Oire Software.
- [ ] Create `src/Ondine/Ondine.csproj` (`WinExe`, `net10.0`, `RuntimeIdentifier` `win-x64`, `RootNamespace` `Oire.Ondine`, `AssemblyName` `ondine`):
  - `Nullable`, `ImplicitUsings`, `TreatWarningsAsErrors`, and `MSBuildTreatWarningsAsErrors` so wxKit's catalog warnings fail the build.
  - `WarningsNotAsErrors` `NU1901;NU1902;NU1903;NU1904`, so NuGet security advisories stay warnings.
  - GitVersion.MsBuild with `IncludeSourceRevisionInInformationalVersion=false`.
  - `SatelliteResourceLanguages` `en;ru;uk;fr;he;de`.
  - Packages: `WxKit`, `MonoTorrent` pinned to `3.9.0-alpha.unstable.rev0000`, and the template's Serilog packages.
  - `InternalsVisibleTo` `Ondine.Tests`.
  - `PublishAot` false.
- [ ] Port the constants from the template:
  - **`App.cs`:**
    - `Name = "Ondine"`, used as the gettext domain, the folder and file names.
    - `AppUserModelId = "Oire.Ondine"`.
    - `ToastShortcutPath = @"Oire\Ondine.lnk"`, relative to the Start menu's Programs folder.
    - A pure helper, `ResolveDataFolder(string baseDirectory, string appData)`: `userdata\` next to the exe when that folder exists, otherwise `%APPDATA%\Oire\Ondine`. `DataFolder` and `IsPortable` are computed from it.
  - `ExitCode.cs` and `Logging.cs` (the log file name constants).
- [ ] Write `Program.cs` following wxKit's template:
  - The Serilog setup and the unhandled-exception handlers.
  - `Application.UnhandledException` logged and marked `Handled`.
  - `Application.Run` showing an empty `MainWindow` (a `Frame` titled "Ondine").
  - Translations come in Task 9.
- [ ] Write `Ondine.slnx` with `/src/`, `/tests/` and solution-item folders.
- [ ] Write `.github/workflows/dotnet.yml` from plan-cake's. It runs restore, format check and build only; Task 2 adds the test step, and Task 9 adds the pinned gettext download and the catalog check.
- [ ] Write the first documents:
  - `README.md`: what Ondine is, building from source, license.
  - `CHANGELOG.md`: Keep a Changelog, with an Unreleased section.
  - `CLAUDE.md`: adapted from plan-cake's, with the accessibility, localization, threading and layering rules from this plan's Context and Development approach.
- [ ] `dotnet build Ondine.slnx` and the format check succeed, and the window opens and closes cleanly by hand.

### Task 2: Set up the test project with wxKit's GUI-thread harness

#### Files
- Create: `tests/Ondine.Tests/Ondine.Tests.csproj`, `tests/Ondine.Tests/Program.cs`, `tests/Ondine.Tests/Gui.cs`, `tests/Ondine.Tests/xunit.runner.json`
- Create: `tests/Ondine.Tests/AppConstantsTests.cs`, `tests/Ondine.Tests/Ui/MainWindowTests.cs`
- Modify: `Ondine.slnx`, `.github/workflows/dotnet.yml`

#### Steps
- [ ] Create `Ondine.Tests.csproj` on xunit.v3:
  - `OutputType` `Exe`, `XunitAutoGeneratedEntryPoint` false, the same target, runtime and warning settings as the app.
  - Packages: AwesomeAssertions, coverlet.collector.
  - A project reference to `src/Ondine`.
- [ ] Copy `Program.cs` and `Gui.cs` from `C:\repos\oire\wxkit\tests\WxKit.Tests\`, cut down to what an application needs:
  - The runner starts inside `Application.Run`.
  - `Gui.Run`/`Gui.WithFrame` run test bodies on the GUI thread.
  - Unhandled exceptions are collected.
- [ ] Add `xunit.runner.json` with `parallelizeTestCollections` false.
- [ ] tests for `App.ResolveDataFolder`, using temp folders: `%APPDATA%\Oire\Ondine` when there's no `userdata\` folder, and `userdata\` when there is one; the settings path is inside the data folder.
- [ ] GUI test in `Ui/MainWindowTests.cs`: `MainWindow` builds on the GUI thread, its `AccessibilityInfo` name is "Ondine", and disposing it raises no unhandled exception.
- [ ] Add `dotnet test --project tests/Ondine.Tests` to the CI workflow; it passes locally and in CI.

### Task 3: Bind every engine socket to one address (go/no-go)

#### Files
- Create: `src/Ondine/Engine/Binding/BindAddress.cs`, `src/Ondine/Engine/Binding/BindingUnavailableException.cs`
- Create: `src/Ondine/Engine/Binding/BoundSocketConnector.cs`
- Create: `src/Ondine/Engine/Binding/HttpHandlerHolder.cs`
- Create: `src/Ondine/Engine/Binding/BoundUdpTrackerConnection.cs`
- Create: `src/Ondine/Engine/Binding/NullPortForwarder.cs`, `src/Ondine/Engine/Binding/NullLocalPeerDiscovery.cs`
- Create: `src/Ondine/Engine/EngineOptions.cs`, `src/Ondine/Engine/EngineBuilder.cs`
- Create: `THIRD-PARTY-NOTICES.txt`
- Modify: `src/Ondine/Ondine.csproj` (copy `THIRD-PARTY-NOTICES.txt` to the output)
- Create: `tests/Ondine.Tests/Engine/Binding/LoopbackServers.cs`, `tests/Ondine.Tests/Engine/Binding/BindingTests.cs`, `tests/Ondine.Tests/Engine/Binding/EngineBuilderTests.cs`, `tests/Ondine.Tests/ThirdPartyNoticesTests.cs`

#### Steps
- [ ] Write `BindAddress`, a thread-safe holder with three modes:
  - **Any:** the kill switch is off.
  - **Bound:** an IPv4 address and an optional IPv6 address. Only a global unicast IPv6 address is accepted: never link-local `fe80::`, never a temporary address.
  - **Blocked.**
  - `For(AddressFamily)` returns the address to bind for that family, `IPAddress.Any`/`IPv6Any` when the mode is Any, and throws `BindingUnavailableException` when blocked or when there's no address for that family.
  - A `Changed` event.
- [ ] Write `BoundSocketConnector` (`ISocketConnector`). For each connection it:
  - Reads `BindAddress.For(remote.AddressFamily)` at call time.
  - Creates the socket and binds it to `(address, 0)`.
  - Connects with the caller's cancellation token.
  - Fails closed: an exception from `BindAddress` stops it before any socket is opened.
- [ ] Write `HttpHandlerHolder`:
  - It owns the current `SocketsHttpHandler`, whose `ConnectCallback` binds to `BindAddress.For(...)` before connecting. `PooledConnectionLifetime` is 1 minute as a safety net.
  - On every `BindAddress.Changed` (block, rebind, switch on or off), it swaps in a fresh handler and disposes the old one, so no pooled connection outlives a rebind.
  - The HTTP client creator reads `holder.Current` on every call.
- [ ] Write `BoundUdpTrackerConnection`: a copy of MonoTorrent's `UdpTrackerConnection` from tag `release-v3.9.0-alpha-0000`, changed to create `new UdpClient(new IPEndPoint(BindAddress.For(family), 0))` per request. Credit MonoTorrent (MIT) in `THIRD-PARTY-NOTICES.txt` and in a header comment.
- [ ] Write `EngineOptions` (port, maximum connections, download and upload limits) and `EngineBuilder`. The builder creates `EngineSettings` and `Factories` from `EngineOptions` and `BindAddress`:
  - `ListenEndPoints` and `DhtEndPoint` on the bound addresses, with no `"ipv6"` entry when there's no IPv6 address.
  - Peer connection creators for `"ipv4"` and `"ipv6"`, both using `BoundSocketConnector`.
  - `WithHttpClientCreator(family => new HttpClient(holder.Current, disposeHandler: false))` and the UDP tracker creator.
  - `AllowPortForwarding` and `AllowLocalPeerDiscovery` always false, with the null port forwarder and null local peer discovery always registered.
  - `ToListenSettings()` for rebinding later through `UpdateSettingsAsync`.
- [ ] Write `LoopbackServers`, test servers that need no admin rights. Each records the source address of what reaches it:
  - A `TcpListener` on 127.0.0.1 that records each accepted connection's `RemoteEndPoint`.
  - A `TcpListener` that answers a minimal `HTTP/1.1 200 OK` response and records the client address. Not `HttpListener`, which needs admin rights.
  - A `UdpClient` on 127.0.0.1 that records each sender.
- [ ] Positive tests: with `BindAddress` bound to 127.0.0.2, each path's connection arrives from 127.0.0.2:
  - `BoundSocketConnector`.
  - An `HttpClient` from the engine's factory.
  - `BoundUdpTrackerConnection`.
  - After a rebind to 127.0.0.3, the next HTTP request arrives from 127.0.0.3, which proves the handler swap.
  - Every attempt has a 5-second cancellation timeout.
- [ ] Negative tests, against one of the machine's own non-loopback IPv4 addresses, with a server listening on `IPAddress.Any`. If the machine has none, the test is skipped with that reason.
  - **Control:** an unbound socket reaches the server.
  - **Bound to 127.0.0.1:**
    - TCP and HTTP fail within 2 seconds, with a socket error from a small allowed set (address not available, network or host unreachable).
    - UDP never reaches the server within 2 seconds.
  - **Blocked:** all three connectors throw `BindingUnavailableException` without opening a socket.
- [ ] tests for `EngineBuilder` and the notices:
  - There are no IPv6 entries when there's no IPv6 address, and IPv6 connections throw.
  - With a global IPv6 address, the IPv6 connector binds to it; a link-local address is refused.
  - Port forwarding and local peer discovery are off with the switch both on and off.
  - `ThirdPartyNoticesTests`, after plan-cake's: every package reference and the copied MonoTorrent file has an entry in `THIRD-PARTY-NOTICES.txt`, and the file is copied to the output.
- [ ] If any path can't be bound without forking, stop here: mark this task "⚠️" and ask the user. Otherwise the validation commands pass.

### Task 4: Wrap MonoTorrent in a torrent service with Ondine's own records

#### Files
- Create: `src/Ondine/Engine/TorrentService.cs`, `src/Ondine/Engine/TorrentInfo.cs`, `src/Ondine/Engine/TorrentStatus.cs`, `src/Ondine/Engine/AddResult.cs`, `src/Ondine/Engine/TorrentFileInfo.cs`, `src/Ondine/Engine/StatusMapping.cs`
- Create: `tests/Ondine.Tests/Engine/TorrentServiceTests.cs`, `tests/Ondine.Tests/Engine/StatusMappingTests.cs`

#### Steps
- [ ] Define the records `Ui/` will see; nothing outside `Engine/` touches MonoTorrent types:
  - `TorrentInfo`: Id (info hash as hex), Name, Status, Progress, Size, DownloadRate, UploadRate, SeedsConnected, SeedsTotal, PeersConnected, PeersTotal, TimeLeft, Ratio, SavePath, ErrorText.
  - `TorrentStatus`: FetchingDetails, Downloading, Seeding, Paused, BlockedByVpn, Error.
  - `AddResult`: Added, AlreadyPresent, Invalid, each with the Id or a reason.
  - `TorrentFileInfo`: the torrent's name, info hash, and its files (index, path, size).
- [ ] Write `TorrentService` over a `ClientEngine` created by `EngineBuilder`:
  - Adding:
    - `ReadTorrentFileAsync(path)` returns a `TorrentFileInfo` without adding anything.
    - `AddMagnetAsync(string uri, string folder)`.
    - `AddTorrentFileAsync(string path, string folder, IReadOnlySet<int>? skippedFiles = null)` gives skipped files `Priority.DoNotDownload`.
    - Duplicates are detected by info hash.
  - `PauseAsync`, `ResumeAsync`, `RemoveAsync(id, deleteFiles)`, `PauseAllAsync`, `ResumeAllAsync`.
  - `GetSnapshot()` returns the list in the order torrents were added.
  - Events, all raised on the thread they happen on:
    - `TorrentAdded`.
    - `TorrentFinished`, only when `OldState == Downloading` and `NewState == Seeding`, so a restored complete torrent going Hashing → Seeding at startup stays silent.
    - `TorrentFailed`.
- [ ] Write `StatusMapping`, following the status mapping in Technical details. ETA = remaining bytes divided by the download rate, unknown when the rate is 0. The ratio uses the cumulative byte counts Task 5 adds; until then, this session's.
- [ ] Handle errors per torrent:
  - A write failure (disk full, missing folder) stops only that torrent, with the reason in `ErrorText`.
  - An invalid magnet link or a broken `.torrent` returns `AddResult.Invalid` with a reason, never an exception. `ReadTorrentFileAsync` reports a broken file the same way.
- [ ] tests for `StatusMapping`:
  - Walk `Enum.GetValues<TorrentState>()` and assert every value is mapped, so a state added by a MonoTorrent update fails the test.
  - ETA and ratio with a zero rate, a finished torrent, and a zero size.
- [ ] tests for `TorrentService`:
  - Duplicate detection.
  - `ReadTorrentFileAsync` lists the files, and skipped files get `DoNotDownload`.
  - `TorrentFinished` fires on Downloading → Seeding, but not on Hashing → Seeding.
  - Invalid magnet links, broken files and a missing folder.

### Task 5: Persist torrents, keep totals, enforce the seeding goal, and prove a real download

#### Files
- Create: `src/Ondine/Engine/TorrentStore.cs`
- Create: `src/Ondine/Engine/SeedingGoal.cs`
- Modify: `src/Ondine/Engine/TorrentService.cs`
- Create: `tests/Ondine.Tests/Engine/TorrentStoreTests.cs`, `tests/Ondine.Tests/Engine/SeedingGoalTests.cs`, `tests/Ondine.Tests/Engine/LoopbackDownloadTests.cs`

#### Steps
- [ ] Write `TorrentStore`, saved in the data folder:
  - The torrent list, `torrents.json`. Shape in Technical details: Id, source (magnet link or stored `.torrent` copy), save folder, skipped files, `userPaused`, `pausedByBlock`, added date, cumulative uploaded and downloaded bytes, seeding seconds.
  - MonoTorrent's cache folder (`cache\`) for metadata and fast-resume data.
  - Write through a temporary file. A damaged list is logged, kept as `torrents.json.bak`, and replaced by an empty one.
- [ ] Keep the totals across restarts:
  - Add this session's `DataBytesSent`/`DataBytesReceived` and the seconds spent seeding to the stored totals on every save and on exit.
  - Compute the ratio and the seeding-time goal from the totals.
  - Save on every add, remove, pause or resume, every 5 minutes, and on exit.
- [ ] Write `SeedingGoal`, an `Engine/` record: stop at a ratio, after a seeding time, or never. `TorrentService.SetSeedingGoal(goal)` applies it, and the service checks once a minute, stopping a torrent that reached its goal with the status Paused and `userPaused` set.
- [ ] tests for `TorrentStore`:
  - A round trip, including both paused flags and the totals.
  - A damaged file.
  - A missing `.torrent` copy: that entry is skipped and logged.
  - Totals keep growing across two simulated sessions.
- [ ] tests for `SeedingGoal`: each kind, and the boundaries, measured on the cumulative totals.
- [ ] Integration test, after MonoTorrent's `IntegrationTests_RealPieceWriter.cs`. It runs on the runner's thread with a 60-second timeout, not inside `Gui.Run`:
  - `TorrentCreator` makes a small torrent.
  - `TrackerServer` runs on `TrackerListenerFactory.CreateUdp(IPAddress.Loopback, port)`.
  - Two `TorrentService` instances bound to 127.0.0.1, each with DHT off and its own temp folder. One seeds and the other downloads to completion.
  - `TorrentFinished` fires once, and the files match.

### Task 6: Settings service with JSON storage

#### Files
- Create: `src/Ondine/Services/Settings.cs`, `src/Ondine/Services/SettingsStore.cs`, `src/Ondine/Services/SettingsJsonContext.cs`, `src/Ondine/Services/SettingsMapping.cs`
- Modify: `src/Ondine/Program.cs`
- Create: `tests/Ondine.Tests/Services/SettingsStoreTests.cs`, `tests/Ondine.Tests/Services/SettingsMappingTests.cs`

#### Steps
- [ ] Define the `Settings` records with defaults (shape in Technical details):
  - `General`: interface language "System", start with Windows off, close to tray off, download folder = the user's Downloads folder, ask before adding off.
  - `Connection`: port 0 (random), connection limits, speed limits 0 (unlimited), seeding goal ratio 2.0.
  - `Vpn`: off, no adapter, automatic resume off, first-run prompt not shown yet.
  - `Notifications`: every event on, toasts on.
  - `View`: every column visible in the default order, sorted by added date.
- [ ] Write `SettingsStore`:
  - `Load()`: a missing file gives the defaults and writes them. A damaged file is logged, kept as `settings.json.bak`, and replaced by the defaults.
  - `Save()` writes through a temporary file and returns whether it succeeded.
  - `Changed` event.
  - `OverrideFilePath` for tests.
- [ ] Use a source-generated `JsonSerializerContext`. Unknown properties are ignored and missing ones take defaults, so later versions can add settings.
- [ ] Write `SettingsMapping`: `Connection` → `EngineOptions` and `SeedingGoal`. `Program` loads settings and passes the mapped records to `EngineBuilder` and `TorrentService`.
- [ ] tests for `SettingsStore`: round trip, missing file, damaged file, missing properties, and unknown properties.
- [ ] tests for `SettingsMapping`: each seeding-goal kind and unlimited speeds.

### Task 7: The kill switch

#### Files
- Create: `src/Ondine/KillSwitch/AdapterInfo.cs`, `src/Ondine/KillSwitch/INetworkSource.cs`, `src/Ondine/KillSwitch/WindowsNetworkSource.cs`
- Create: `src/Ondine/KillSwitch/AdapterMatcher.cs`, `src/Ondine/KillSwitch/KillSwitch.cs`, `src/Ondine/KillSwitch/KillSwitchState.cs`, `src/Ondine/KillSwitch/KillSwitchOptions.cs`
- Create: `src/Ondine/Engine/IEngineControl.cs`
- Modify: `src/Ondine/Engine/TorrentService.cs`, `src/Ondine/Engine/TorrentStore.cs`, `src/Ondine/Program.cs`
- Create: `tests/Ondine.Tests/KillSwitch/KillSwitchTests.cs`, `tests/Ondine.Tests/KillSwitch/AdapterMatcherTests.cs`, `tests/Ondine.Tests/KillSwitch/FakeNetworkSource.cs`, `tests/Ondine.Tests/Engine/BlockSetTests.cs`

#### Steps
- [ ] Write the adapter side:
  - `AdapterInfo`: Name, Id, Description, Kind, IsUp, IPv4, and IPv6, which holds only a global unicast address.
  - `INetworkSource`: `GetAdapters()` and a `Changed` event.
  - `WindowsNetworkSource`, built on `NetworkInterface.GetAllNetworkInterfaces()`, `NetworkChange.NetworkAddressChanged` and `NetworkAvailabilityChanged`. Loopback and adapters that are down are listed but marked.
- [ ] Write `AdapterMatcher`: an exact name match first, then the stored Id. The built-in Windows VPN's PPP adapters can get a new Id on each connection; the name stays the same.
- [ ] Write `IEngineControl`, implemented by `TorrentService`:
  - `StartAsync()`: the first start. Every restored torrent the user didn't pause starts, including those paused by an earlier block, and the block set is cleared.
  - `StopForBlockAsync()`: stops every running torrent and adds it to the block set (persisted as `pausedByBlock`, not `userPaused`), so its status reads Blocked by VPN.
  - `RebindAsync(IPAddress? v4, IPAddress? v6)`.
  - `ResumeAfterBlockAsync()`: starts only the torrents in the block set, then clears it.
- [ ] Give `TorrentService` the user's side of a block:
  - `ResumeAsync` while the kill switch is Blocked does nothing and returns `ResumeResult.BlockedByVpn`.
  - While Protected, resuming a block-paused torrent by hand removes it from the block set.
  - Pausing a block-paused torrent by hand turns it into a user pause.
- [ ] Write `KillSwitch`, following the flow in Technical details:
  - **States:** Off, Protected and Blocked, plus a reason.
  - **Inputs:** `KillSwitchOptions` (enabled, adapter name and Id, automatic resume), mapped from `Settings.Vpn` in `Program`.
  - **When it checks:** `Evaluate()` runs on every `Changed` event, on a 2-second timer, and on `Configure(options)`, serialized so two checks never overlap.
  - **Startup:** `StartAsync` runs once, when the first check reaches Off or Protected, never while Blocked.
  - **Turning the switch on while running** (Off → on): block, `StopForBlockAsync`, bind, `RebindAsync`, then `ResumeAfterBlockAsync`, whatever the auto-resume setting, because the user asked for this change.
  - **Turning it off:** `BindAddress` back to Any, `RebindAsync`, and the block set is resumed.
  - **"Changed"** means either the IPv4 or the IPv6 address changed.
  - Raises `StateChanged`.
- [ ] tests for `KillSwitch`, with `FakeNetworkSource` and a recording `IEngineControl`:
  - With the switch off, the engine starts at once with "any" address.
  - With the switch on, the engine never starts without the adapter, and the first start resumes every torrent the user didn't pause, even with automatic resume off.
  - The stop happens before anything else when an address disappears or changes, for IPv4 and IPv6 alike.
  - A later block resumes only with automatic resume on, and only the torrents it paused.
  - Turning the switch on while running goes through stop, bind, resume.
  - Turning it off while Blocked resumes the block set.
  - Overlapping events cause a single stop.
  - A binding failure leaves the state Blocked, with the reason.
- [ ] tests for the block set (`BlockSetTests`) and `AdapterMatcher`:
  - Resume is refused while Blocked.
  - A manual resume while Protected removes the torrent from the block set.
  - The block set survives a save and reload as `pausedByBlock`.
  - `AdapterMatcher`: name match, Id fallback, the PPP case with a new Id, no match.

### Task 8: Command line, single instance, and starting with Windows

#### Files
- Create: `src/Ondine/Services/AddRequest.cs`, `src/Ondine/Services/InputParser.cs`, `src/Ondine/Services/Instance.cs`, `src/Ondine/Services/Autostart.cs`
- Modify: `src/Ondine/Program.cs`
- Create: `tests/Ondine.Tests/Services/InputParserTests.cs`, `tests/Ondine.Tests/Services/AutostartTests.cs`

#### Steps
- [ ] Write `InputParser`, which turns text or a list of paths into add requests:
  - Input: command-line arguments, clipboard text, a clipboard file list, or dropped files.
  - Output: `AddRequest`s (magnet link or `.torrent` path) plus a count of ignored items.
  - Accepts `magnet:?xt=urn:btih:` and `urn:btmh:` links, several links separated by line breaks, and `.torrent` files by extension. Anything else is ignored.
- [ ] Write `Instance`, around wxKit's `SingleInstance.Claim(App.AppUserModelId, args)`:
  - The second copy forwards its arguments and exits with `ExitCode.Success`.
  - The first copy parses forwarded arguments and raises an `ArgumentsReceived` event with the `AddRequest`s; Task 11 wires it to the add flow.
  - It also raises `ActivationRequested`, so the window comes to the front.
- [ ] Write `Autostart`: the `HKCU\Software\Microsoft\Windows\CurrentVersion\Run` value `Ondine` = `"<exe>" --minimized`, written or removed to match the setting. `--minimized` starts in the tray when close to tray is on, otherwise minimized.
- [ ] tests for `InputParser`: one magnet link, several links, text with no magnet link, a mixed file list, `.torrent` names in upper case, an empty clipboard.
- [ ] tests for `Autostart`, against a test registry key: write, remove, and an exe path that contains spaces.

### Task 9: Localization pipeline and language switching

#### Files
- Create: `src/Ondine/locale/Ondine.pot`, `src/Ondine/locale/{ru,uk,fr,he,de}/Ondine.po`
- Create: `src/Ondine/locale/scripts/Check-Catalogs.ps1`, `src/Ondine/locale/README.md`
- Create: `src/Ondine/Utils/LanguageList.cs`
- Modify: `src/Ondine/Ondine.csproj`, `src/Ondine/Program.cs`, `.github/workflows/dotnet.yml`
- Create: `tests/Ondine.Tests/Localization/TranslationCatalogTests.cs`, `tests/Ondine.Tests/Localization/PoCatalog.cs`, `tests/Ondine.Tests/Localization/LanguageListTests.cs`, `tests/Ondine.Tests/Localization/CatalogLoadingTests.cs`

#### Steps
- [ ] In the project file:
  - `<WxKitTranslationDomain>Ondine</WxKitTranslationDomain>`, so the embedded catalogs are named after `App.Name`, not the assembly name `ondine`.
  - `WxKitPoDirectory`/`WxKitTranslationTemplate` set to `locale` and `locale/Ondine.pot`.
  - One `WxKitCatalog` item per language (`locale/<code>/Ondine.po`).
- [ ] Generate the catalogs: first `dotnet build -t:WxKitExtract` writes `locale/Ondine.pot`, then `msginit` makes each language's `.po` from it, with no translations yet. They're filled in Task 17.
- [ ] Write `LanguageList` (the supported codes en, ru, uk, fr, he, de and their native names via `LanguageInfo.Find`).
- [ ] In `Program.cs`, before any window is created:
  - Call `Translations.Use(App.Name, language)` with the settings value ("System" → null).
  - Set `Application.LayoutDirection` from the language.
  - Call `UILocale.UseDefault()`.
- [ ] Write `Check-Catalogs.ps1`, which fails on any fuzzy entry and on a `.po` missing for a supported language. Add the pinned gettext download (from plan-cake's workflow) and this script to CI before the build. Write `locale/README.md` covering extracting (`dotnet build -t:WxKitExtract`), updating (`-t:WxKitUpdateCatalogs`), adding a language, and the «папка» rule for Ukrainian.
- [ ] tests:
  - After sic's `TranslationCatalogTests`: no fuzzy entries, and every supported language has a catalog. Accelerators are already checked by the build's WXKIT warnings, which are errors here.
  - `CatalogLoadingTests`: after `Translations.Use(App.Name, "de")`, `Translations.Current.IsLoaded(App.Name)` is true, for every supported language except English. Once Task 17 has run, also check that a known menu string comes back translated.
  - `LanguageList`.

### Task 10: The main window and the torrent list

#### Files
- Create: `src/Ondine/Ui/TorrentListModel.cs`, `src/Ondine/Ui/TorrentListView.cs`, `src/Ondine/Ui/Formatting.cs`, `src/Ondine/Ui/Columns.cs`, `src/Ondine/Ui/StatusBarText.cs`
- Modify: `src/Ondine/Ui/MainWindow.cs`
- Create: `tests/Ondine.Tests/Ui/TorrentListModelTests.cs`, `tests/Ondine.Tests/Ui/FormattingTests.cs`
- Modify: `tests/Ondine.Tests/Ui/MainWindowTests.cs`

#### Steps
- [ ] Write `TorrentListModel`, plain logic with no wxKit, which takes a new snapshot each second:
  - Keeps the row order stable: by added date, or by the user's chosen column.
  - Re-sorts only when `Sort(column)` is called; a changing value never moves a row by itself.
  - Remembers the focused and selected Ids.
  - Returns the indexes to restore after an update, including when the focused torrent was removed (focus moves to the next row, or the previous one at the end).
- [ ] Write `Formatting`: sizes, speeds, percentages, time left (unknown shows as "Unknown") and ratios in the interface language's culture, plus the status words through `_()`. Write `Columns`: the column definitions with their `_()` headings, in the order and visibility from `Settings.View`.
- [ ] Write `TorrentListView`, a virtual `ListView` (`Report | Virtual`):
  - `OnGetItemText` reads from the model.
  - Preceded by a `StaticText` "Torrents", with `SetAccessibleName("Torrents")` as well.
  - A 1-second `Timer` takes the snapshot, updates the model, calls `SetItemCount` and `RefreshItems`, and restores focus and selection.
  - A column click sorts by that column.
  - `ItemActivated` (Enter or double-click) opens Details.
- [ ] Give `MainWindow` its status bar, menus and event wiring:
  - **Status bar:** the VPN state, total speeds and counts (`StatusBarText`), plus a `LiveRegion` for announcements.
  - **File menu:** Add from clipboard (Ctrl+V), Open torrent file… (Ctrl+O), Settings… (Ctrl+,), Exit.
  - **Torrent menu:** Pause or resume (Ctrl+P), Remove… (Delete), Details…, Open download folder (Ctrl+E), Pause all, Resume all. Details… has no accelerator, so Enter isn't captured across the window; the list's `ItemActivated` handles Enter.
  - **View menu:** a Sort by submenu.
  - **Help menu:** About.
  - The Torrent menu items are wired in Tasks 11 and 12.
  - Every handler of `TorrentService` and `KillSwitch` events goes through `Application.Post`.
- [ ] tests for `TorrentListModel`: focus survives value changes, no automatic re-sort, explicit re-sort, removing the focused torrent, an empty list.
- [ ] tests for `Formatting`: units, zero values, unknown time left, French and Hebrew cultures.
- [ ] GUI tests in `MainWindowTests`:
  - The list's `AccessibilityInfo` role is a list and its name is "Torrents".
  - The headings follow `Settings.View`.
  - Every menu item has a mnemonic, with no duplicates per menu level.
  - Raising `TorrentFinished` and `KillSwitch.StateChanged` from a background thread updates the window without an unhandled exception.

### Task 11: Adding torrents from the keyboard, the clipboard, drops and other programs

#### Files
- Create: `src/Ondine/Ui/AddTorrentDialog.cs`, `src/Ondine/Ui/AddFlow.cs`
- Modify: `src/Ondine/Ui/MainWindow.cs`, `src/Ondine/Program.cs`
- Create: `tests/Ondine.Tests/Ui/AddFlowTests.cs`, `tests/Ondine.Tests/Ui/AddTorrentDialogTests.cs`

#### Steps
- [ ] Write `AddFlow`, which turns `AddRequest`s into `TorrentService` calls and one result: how many were added, which were already in the list, which were invalid and why, and the Id to focus.
- [ ] Wire the four ways in to `AddFlow`:
  - **Ctrl+V:** `Clipboard.HasFiles`/`GetFiles` first, then `HasText`/`GetText`, through `InputParser`.
  - **Ctrl+O:** a `FileDialog` with `Open | FileMustExist | Multiple` and a `*.torrent` filter.
  - **Dropping:** `DragAcceptFiles(true)` and the `DropFiles` event.
  - **Other programs:** `Instance.ArgumentsReceived` (through `Application.Post`), and `ActivationRequested` raising the window.
- [ ] After adding:
  - Focus and select the first added torrent.
  - Announce through `LiveRegion` (medium priority) with `_n`: "Added 3 torrents", "Already in the list: <name>", "2 items were not torrents and were skipped".
  - For invalid input, show a `MessageDialog` with the reason, and still add the valid ones.
- [ ] Write `AddTorrentDialog`, shown only when "Ask where to save and which files" is on:
  - **When several are added at once:** one dialog per torrent, in turn. Its title names the torrent and its position ("Add torrent 2 of 3"), and Cancel skips only that torrent.
  - **Fields:** a save folder (a text field with a Browse… button), and, for `.torrent` files, a checkable `ListView` of the files with sizes, from `ReadTorrentFileAsync`. The unchecked ones are passed as `skippedFiles`.
  - **Magnet links** show only the folder, because their file list isn't known until the metadata arrives.
  - OK and Cancel; Escape cancels.
- [ ] tests for `AddFlow`: all added, a mixture with duplicates and invalid items, nothing usable, the focus target, and skipped files reaching `AddTorrentFileAsync`.
- [ ] GUI tests for `AddTorrentDialog`: every field has a label and an accessible name, the title shows the position, and Escape maps to Cancel.

### Task 12: Pause, resume, remove, open the folder, and the context menu

#### Files
- Create: `src/Ondine/Ui/RemoveConfirmation.cs`, `src/Ondine/Ui/TorrentActions.cs`
- Modify: `src/Ondine/Ui/MainWindow.cs`
- Create: `tests/Ondine.Tests/Ui/RemoveConfirmationTests.cs`, `tests/Ondine.Tests/Ui/TorrentActionsTests.cs`

#### Steps
- [ ] Write `TorrentActions`, plain logic, which decides what Ctrl+P does and what to announce:
  - **Choosing pause or resume:** if every selected torrent is paused, resume them; otherwise pause them all.
  - **Announcements** (medium priority): "Paused <name>", "Resumed <name>", or "Paused 3 torrents" for several.
  - **While Blocked:** resuming is refused, and the announcement is "Blocked by VPN".
  - Pause all and Resume all announce the same way.
- [ ] **Remove (Delete):** `RemoveConfirmation` builds a `MessageDialog` with `YesNoCancel`:
  - `SetYesNoCancelLabels` gives "&Remove, keep files", "Remove and &delete files" and "Cancel".
  - The default button is the one that keeps the files. Escape and the close button mean Cancel.
  - The result is mapped to an enum and passed to `RemoveAsync`.
- [ ] **Open download folder (Ctrl+E):** `Desktop.Open(folder)`. A missing folder shows an error.
- [ ] **Context menu:** the context menu key and right-click (the `ContextMenu` event) open a popup with the Torrent menu's items, positioned at the focused row.
- [ ] tests for `TorrentActions`: all paused, a mix of paused and running, a single torrent, several, and resume refused while Blocked.
- [ ] tests for `RemoveConfirmation`, building the dialog on the GUI thread without showing it:
  - The labels.
  - The button ids map to Keep, Delete and Cancel.
  - The style includes `Cancel`, so Escape returns the Cancel id.

### Task 13: The Details dialog

#### Files
- Create: `src/Ondine/Ui/DetailsDialog.cs`
- Modify: `src/Ondine/Engine/TorrentService.cs` (add `GetDetailsAsync(id)` and `GetPeersAsync(id)` returning Ondine records)
- Create: `src/Ondine/Engine/TorrentDetails.cs`
- Create: `tests/Ondine.Tests/Ui/DetailsDialogTests.cs`, `tests/Ondine.Tests/Engine/TorrentDetailsTests.cs`

#### Steps
- [ ] Add `TorrentDetails` to `Engine/`:
  - General: folder, size, added date, info hash, comment, and tracker status per tracker.
  - Files: path, size, progress.
  - Peers: address, client, direction, progress, down and up rate, seed or not.
- [ ] Write `DetailsDialog`, a `Dialog` with a `Notebook` and three tabs:
  - **General:** read-only text fields, each with a label.
  - **Files:** a `ListView`.
  - **Peers:** a `ListView` that does **not** refresh by itself. F5 and a "&Refresh" button reload it and announce "Refreshed, 12 peers".
  - A Close button, which Escape also triggers.
- [ ] Open it from the list's `ItemActivated` or Torrent → Details…; the title is the torrent's name.
- [ ] tests for `TorrentDetails` mapping, with no peers and no trackers.
- [ ] GUI tests:
  - The three tab names.
  - The two lists have names ("Files", "Peers").
  - Every General field has a label.
  - Escape closes.

### Task 14: The Settings dialog

#### Files
- Create: `src/Ondine/Ui/SettingsDialog.cs`, `src/Ondine/Ui/Settings/GeneralPage.cs`, `src/Ondine/Ui/Settings/ConnectionPage.cs`, `src/Ondine/Ui/Settings/VpnPage.cs`, `src/Ondine/Ui/Settings/NotificationsPage.cs`
- Create: `src/Ondine/Ui/Settings/SettingsApplier.cs`
- Modify: `src/Ondine/Ui/MainWindow.cs`, `src/Ondine/Program.cs`
- Create: `tests/Ondine.Tests/Ui/SettingsDialogTests.cs`, `tests/Ondine.Tests/Ui/SettingsApplierTests.cs`

#### Steps
- [ ] Write `SettingsDialog` after wxKit's `samples/Settings/SettingsDialog.cs`:
  - A `Dialog` with a `Notebook` of four pages and a `StdDialogButtonSizer` with OK, Cancel and Apply. Escape cancels.
  - Each page reads from a copy of `Settings`, and writes back only on OK or Apply.
- [ ] **General page:**
  - Interface language: a choice listing "System" first, then native names from `LanguageList`.
  - Checkboxes: start with Windows, close to tray, ask where to save and which files.
  - Default download folder, with a Browse… button.
  - Changing the language shows a note that it applies after a restart.
  - A "&Columns" section listing every column with a checkbox and Move up/Move down buttons. The Name column can't be hidden.
- [ ] **Connection page:**
  - Port (0 = random), maximum connections, download and upload limits in KB/s (0 = unlimited).
  - Seeding goal: a choice of Ratio, Time or Never, plus its value.
  - Validation errors name the field and the allowed range.
- [ ] **VPN protection page:**
  - On/off checkbox.
  - An adapter choice listing name and description, with a "&Refresh" button.
  - Automatic resume checkbox.
  - The current state as read-only text.
  - A static note on TUN mode for proxy-based tools.
- [ ] **Notifications page:** a checkbox for each event (download finished, VPN lost, VPN back, errors), and whether toasts are shown.
- [ ] Write `SettingsApplier`, which on OK or Apply saves through `SettingsStore` and then hands each change to the part that owns it:
  - **General:** `Autostart`, the default folder, the ask-before-adding flag, and the list's columns. A language change is saved and shown on the next start.
  - **Connection:** the engine through `UpdateSettingsAsync` (port, connections, limits, via `SettingsMapping`), and `TorrentService.SetSeedingGoal`.
  - **VPN protection:** `KillSwitch.Configure`.
  - **Notifications:** `NotificationRules`.
- [ ] GUI tests:
  - Every input on every page has a label and an accessible name.
  - The tab names.
  - Escape cancels without saving.
  - Validation rejects an out-of-range port.
- [ ] tests for `SettingsApplier`, with fakes for the engine, the kill switch and `Autostart`: each page's change reaches its owner, and Cancel reaches none of them.

### Task 15: Tray icon, notifications and announcement routing

#### Files
- Create: `src/Ondine/Ui/TrayIcon.cs`, `src/Ondine/Ui/TrayTooltip.cs`, `src/Ondine/Ui/Notifier.cs`, `src/Ondine/Services/NotificationRules.cs`, `src/Ondine/Ui/FirstRunPrompt.cs`
- Modify: `src/Ondine/Ui/MainWindow.cs`, `src/Ondine/Program.cs`
- Create: `tests/Ondine.Tests/Services/NotificationRulesTests.cs`, `tests/Ondine.Tests/Ui/NotifierTests.cs`, `tests/Ondine.Tests/Ui/TrayTooltipTests.cs`, `tests/Ondine.Tests/Ui/FirstRunPromptTests.cs`

#### Steps
- [ ] Write `NotificationRules`, plain logic that decides for each event whether to show a notification, using the settings and the event kind:
  - Background events: finished, VPN lost, VPN back, error.
  - User-action feedback always goes to `LiveRegion` and never to a notification.
- [ ] Write `Notifier`, which sends notifications through small interfaces (a notification sink, an announcer), so tests can use fakes:
  - **Installed:** at startup, `NotificationMessage.MswUseToasts(<Start menu Programs>\App.ToastShortcutPath, App.AppUserModelId)` once.
    - Before relying on it, check in wxWidgets' source (`native/wxWidgets/src/msw/notifmsg.cpp` under `C:\repos\oire\wxkit`) what it does when the shortcut is missing. Make sure an installed copy never creates a second shortcut.
  - **Portable:** skip `MswUseToasts` and call `NotificationMessage.UseTaskBarIcon(trayIcon)`, so notifications appear as tray balloons and no shortcut is created.
  - Notifications are disposable `NotificationMessage`s, and "VPN lost" gets the warning icon.
  - In-window feedback goes through `LiveRegion`: high priority for VPN lost, medium otherwise.
  - Every kill switch change also updates the status bar.
- [ ] Write `TrayIcon` (`TaskBarIcon`):
  - Menu: Show, Pause all, Resume all, Exit.
  - The tooltip text comes from `TrayTooltip`, plain logic: "Ondine: <VPN state>, <n> downloading".
  - A double click shows the window.
  - When "close to tray" is on, closing the window hides it to the tray.
  - The icon is disposed on exit.
- [ ] Write `FirstRunPrompt`. On the first start, a `MessageDialog` with `OK | Cancel` explains the kill switch in two sentences:
  - `SetOKCancelLabels` gives "&Set up VPN protection" and "&Not now".
  - OK opens the VPN page of Settings. Escape and the close button mean Not now.
  - The answer is recorded in settings.
- [ ] tests:
  - `NotificationRules`: each event with notifications on and off, and each event turned off on its own.
  - `Notifier`, with fakes: each event reaches the right sink, portable mode never calls the toast setup, and VPN lost is high priority.
  - `TrayTooltip` text.
  - `FirstRunPrompt`: the labels, the id mapping, and the Cancel style, built without showing.

### Task 16: Coverage tests for every window: mnemonics, labels and right-to-left

#### Files
- Create: `tests/Ondine.Tests/Ui/WindowCatalog.cs`, `tests/Ondine.Tests/Ui/MnemonicTests.cs`, `tests/Ondine.Tests/Ui/LabelTests.cs`, `tests/Ondine.Tests/Ui/TextDirectionTests.cs`

#### Steps
- [ ] Write `WindowCatalog`, a hand-written list that builds every Ondine `Frame` and `Dialog` subclass: `MainWindow`, `AddTorrentDialog`, `DetailsDialog`, `SettingsDialog`.
  - A reflection test compares it with every non-abstract `Frame` and `Dialog` subclass in the Ondine assembly, and fails when one is missing, as plan-cake's `MnemonicTests` does.
  - The message dialogs built by `RemoveConfirmation` and `FirstRunPrompt` aren't subclasses; their own tests (Tasks 12 and 15) check their labels.
- [ ] `MnemonicTests`, in every language in `LanguageList`:
  - No duplicate `&` letter in any menu level, or among the labels, buttons and checkboxes of one window or page.
  - Every button and checkbox has a mnemonic. The exception is stock buttons (`StandardId` Ok, Cancel, Apply and Close), whose labels come from wxWidgets.
- [ ] `LabelTests`: every text field, choice, spin control and list in every window has a non-empty accessible name.
- [ ] `TextDirectionTests`: in Hebrew every window's `LayoutDirection` is right to left, and in English left to right.
- [ ] All of these run in the GUI harness.

### Task 17: Translate the interface

#### Files
- Modify: `src/Ondine/locale/Ondine.pot`, `src/Ondine/locale/{ru,uk,fr,he,de}/Ondine.po`
- Modify: `tests/Ondine.Tests/Localization/CatalogLoadingTests.cs`

#### Steps
- [ ] Regenerate the template with `dotnet build -t:WxKitExtract` and merge it into every catalog with `-t:WxKitUpdateCatalogs`.
- [ ] Translate Russian, Ukrainian (with «папка», never «тека»), French, Hebrew and German in full:
  - Keep `{0}` placeholders and `\t` shortcuts.
  - Choose mnemonics that don't collide.
  - Use the plural forms from each catalog's header.
- [ ] Write a glossary at `src/Ondine/help/glossaries/<code>.json` for the fixed terms (torrent, seed, peer, magnet link, kill switch, adapter, Blocked by VPN), for the manual to use later.
- [ ] Turn on the translated-string check in `CatalogLoadingTests` (a known menu string comes back in German).
- [ ] `Check-Catalogs.ps1`, `MnemonicTests` and the build pass with no WXKIT warnings.

### Task 18: Installer, file associations and the toast shortcut

#### Files
- Create: `installer/ondine.iss`, `installer/Build-Installer.ps1`, `installer/build-installer.bat`, `installer/signing.example.json`, `installer/CodeDependencies.iss`
- Create: `installer/Languages/Custom.{en,ru,uk,fr,he,de}.isl`
- Create: `tests/Ondine.Tests/InstallerTests.cs`

#### Steps
- [ ] Adapt plan-cake's installer files:
  - A new permanent `AppId`; `DefaultDirName={autopf}\Oire\Ondine`.
  - Dependencies: only the base **.NET 10 Runtime**. The app doesn't use WinForms or WPF, so it needs neither the Desktop Runtime nor WebView2.
  - `Build-Installer.ps1` without plan-cake's `Compile-Translations.ps1` step, since the build embeds the catalogs.
  - The `[Files]` list matching `$ShippedItems` in `Build-Installer.ps1`, including wxKit's native libraries next to the exe and `THIRD-PARTY-NOTICES.txt`.
  - A portable zip with an empty `userdata\` folder.
  - Signing through the same Azure setup.
- [ ] Create the Start-menu shortcut in `[Icons]` at `{autoprograms}\Oire\Ondine`, which matches `App.ToastShortcutPath`, with `AppUserModelID: "Oire.Ondine"`, which matches `App.AppUserModelId`.
- [ ] Register file associations in `[Registry]`, after plan-cake's pattern:
  - The ProgID `Ondine.Torrent` (open verb `"{app}\ondine.exe" "%1"`), listed in `.torrent` `OpenWithProgids`.
  - A `magnet` URL protocol (`URL Protocol` value, the same open command).
  - `Capabilities` with `FileAssociations` and `URLAssociations`, and `RegisteredApplications`.
  - Never take over the default silently; the user picks Ondine in Windows' Default apps.
- [ ] Write `Custom.<code>.isl` for all six languages, each with every key of `Custom.en.isl`, saved as UTF-8 with a BOM.
- [ ] `InstallerTests`, after plan-cake's:
  - Every `.isl` has all keys and a BOM.
  - Every language has a `[Languages]` line.
  - `[Files]` matches `$ShippedItems`.
  - The `[Icons]` shortcut path and `AppUserModelID` equal `App.ToastShortcutPath` and `App.AppUserModelId`.

### Task 19: Update documentation

#### Files
- Modify: `README.md`, `CLAUDE.md`, `CHANGELOG.md`
- Create: `docs/leak-testing.md`

#### Steps
- [ ] README:
  - What Ondine is and isn't.
  - Installing, and making Ondine the handler for `.torrent` and `magnet:` in Default apps.
  - The kill switch in plain words:
    - Which VPNs work, and TUN mode for proxy-based tools.
    - That Resume waits while the VPN is down.
    - The DNS caveat, and that PPTP is cryptographically broken.
  - Incoming connections: Ondine never opens router ports itself (no UPnP or NAT-PMP). Users without a VPN can forward the port in their router by hand and set it in Settings; with a VPN, use the provider's port forwarding where it exists.
  - Keyboard shortcuts.
  - Building from source, including gettext.
  - License.
- [ ] `CLAUDE.md`:
  - The layering rule: `Ui/` vs `Engine/` and `KillSwitch/`, and `Engine/` options mapped from `Settings`.
  - The threading rule: `Application.Post` in every `Ui/` handler of an engine or kill switch event.
  - Kill switch rules:
    - Stop first, and fail closed.
    - Every new socket path goes through `Engine/Binding`, and addresses are decided at call time.
    - Swap the HTTP handler on every rebind.
    - Task 3's tests must stay.
  - The wxKit gotchas from this plan's Context: no `GetItemData`/`SortItems`, no task dialog, the GUI-thread rule, the translation domain, and the toast shortcut.
  - The MonoTorrent pin and what to check when moving it: the settings API, `DhtEndPoint`, the UDP tracker copy, and the `TorrentState` test.
  - Localization rules.
- [ ] `docs/leak-testing.md`, the manual release check:
  - **Capture:** `pktmon` on the physical adapter, filtered to Ondine's port, plus ipleak.net's torrent detection magnet link.
  - **VPNs:** WireGuard, OpenVPN, a Windows built-in VPN (IKEv2 or SSTP, plus PPTP), AmneziaWG, and sing-box or v2rayN in TUN mode.
  - **Cases:**
    - Disconnecting mid-download, and reconnecting with a new IP.
    - Sleep and wake, and switching Wi-Fi.
    - Starting before the VPN.
    - Turning the switch on while downloading.
  - **Passing:** no BitTorrent packets on the physical adapter, and ipleak.net never shows the real IP.
- [ ] `CHANGELOG.md`: an Unreleased entry listing v1's features.

## Technical details

### Folder layout

```
src/Ondine/
  Program.cs
  Engine/          TorrentService, TorrentInfo, TorrentStatus, StatusMapping, AddResult,
                   TorrentFileInfo, TorrentStore, SeedingGoal, EngineOptions, TorrentDetails,
                   IEngineControl, EngineBuilder
  Engine/Binding/  BindAddress, BindingUnavailableException, BoundSocketConnector,
                   HttpHandlerHolder, BoundUdpTrackerConnection, NullPortForwarder,
                   NullLocalPeerDiscovery
  KillSwitch/      AdapterInfo, INetworkSource, WindowsNetworkSource, AdapterMatcher,
                   KillSwitch, KillSwitchState, KillSwitchOptions
  Services/        Settings, SettingsStore, SettingsJsonContext, SettingsMapping, AddRequest,
                   InputParser, Instance, Autostart, NotificationRules
  Ui/              MainWindow, TorrentListView, TorrentListModel, Columns, Formatting,
                   StatusBarText, AddFlow, AddTorrentDialog, TorrentActions, RemoveConfirmation,
                   DetailsDialog, SettingsDialog, Settings/*Page, Settings/SettingsApplier,
                   TrayIcon, TrayTooltip, Notifier, FirstRunPrompt
  Utils/           Constants/App, Constants/ExitCode, Constants/Logging, LanguageList
  locale/          Ondine.pot, <code>/Ondine.po, scripts/Check-Catalogs.ps1
  help/            glossaries/ (the manual comes later, see Post-completion)
tests/Ondine.Tests/  Program.cs, Gui.cs, plus folders mirroring src
installer/
docs/plans/, docs/leak-testing.md
THIRD-PARTY-NOTICES.txt
```

### Data files

Everything lives in the data folder: `%APPDATA%\Oire\Ondine\`, or `userdata\` next to the exe in portable mode.
- `settings.json`
- `torrents.json`
- `torrents\<id>.torrent`: copies of added `.torrent` files.
- `cache\`: MonoTorrent's metadata and fast-resume data.
- `logs\`

### `settings.json` shape

```json
{
  "general": { "language": "System", "startWithWindows": false, "closeToTray": false,
               "downloadFolder": "C:\\Users\\<user>\\Downloads", "askBeforeAdding": false },
  "connection": { "port": 0, "maxConnections": 200, "downloadLimitKBps": 0, "uploadLimitKBps": 0,
                  "seedingGoal": { "kind": "Ratio", "ratio": 2.0, "hours": 0 } },
  "vpn": { "enabled": false, "adapterName": null, "adapterId": null, "autoResume": false,
           "firstRunPromptShown": false },
  "notifications": { "finished": true, "vpnLost": true, "vpnBack": true, "errors": true,
                     "toasts": true },
  "view": { "columns": ["Name", "Status", "Progress", "Size", "DownloadSpeed", "UploadSpeed",
                        "Seeds", "Peers", "TimeLeft", "Ratio"], "sortBy": "Added" }
}
```

### `torrents.json` shape

```json
{
  "version": 1,
  "torrents": [
    { "id": "<info hash hex>", "source": { "kind": "Magnet", "value": "magnet:?xt=urn:btih:…" },
      "saveFolder": "C:\\Users\\<user>\\Downloads", "skippedFiles": [],
      "userPaused": false, "pausedByBlock": false, "added": "2026-11-25T10:00:00Z",
      "uploadedBytes": 0, "downloadedBytes": 0, "seedingSeconds": 0 }
  ]
}
```

For a `.torrent` file, the source is `{ "kind": "File", "value": "torrents\\<id>.torrent" }`.

### Kill switch flow

Each `Evaluate()` runs on an adapter change event, the 2-second timer or `Configure`, never two at once. Every change of `BindAddress` also swaps the HTTP handler.

- **Switch off:**
  - If it was on before: `BindAddress` is set to Any, then `RebindAsync(null, null)` ("any"), then `ResumeAfterBlockAsync()` if the block set isn't empty.
  - If the engine hasn't started: `StartAsync()`.
  - The state becomes Off.
- **Switch on, adapter missing or without an IPv4 address:**
  - If the engine is running or anything is bound: `BindAddress` is set to Blocked first, then `StopForBlockAsync()`.
  - The engine is never started in this state.
  - The state becomes Blocked, with the reason "<adapter> is not connected".
- **Switch on, adapter present, both addresses unchanged:** nothing happens; the state stays Protected.
- **Switch on, adapter present, an address is new or changed** (IPv4 or IPv6, or the switch was just turned on):
  1. If anything was bound or the engine is running, `BindAddress` is set to Blocked and `StopForBlockAsync()` runs first.
  2. `BindAddress` is set to the new addresses, and `RebindAsync(v4, v6)` runs. If that throws, the state becomes Blocked with the exception's message, and the evaluation stops.
  3. If the engine hasn't started: `StartAsync()`, which starts every torrent the user didn't pause.
  4. Otherwise, `ResumeAfterBlockAsync()` runs in two cases. One is that the switch was just turned on, because the user asked for this change. The other is recovery from an earlier Blocked state with automatic resume on. Otherwise the block set waits for the user.
  5. The state becomes Protected.

What the user can do while blocked:
- **While Blocked:** Resume is refused, with the announcement "Blocked by VPN".
- **While Protected:** resuming a block-paused torrent by hand takes it out of the block set.

`StateChanged` goes to `Notifier` (a notification, a `LiveRegion` announcement and the status bar) and to `TrayIcon` (the tooltip), always through `Application.Post`.

### Status mapping

From MonoTorrent's `TorrentState` to Ondine's status. Every value of the enum must appear here, and `StatusMappingTests` enforces that.
- `Metadata` → FetchingDetails.
- `Hashing`, `Downloading`, `Starting` → Downloading. The same goes for any other checking or fetching state in the alpha, such as `HashingPaused` or `FetchingHashes` if they exist.
- `Seeding` → Seeding.
- `Stopped`, `Stopping` and `Paused` → Paused, or BlockedByVpn when the torrent is in the kill switch's block set.
- `Error` → Error, with `ErrorText` from `Error.Exception.Message` in plain words. "Disk full" and "Folder not found" are recognized from the exception types.

### Announcements

User actions go to `LiveRegion`, at medium priority:
- Added (with `_n`), already in the list, skipped items.
- Paused, resumed, removed, and "Blocked by VPN" when a resume is refused.
- Peers refreshed.

Background events go to notifications (when on) and the status bar:
- Download finished.
- VPN lost: the warning icon, and a high-priority `LiveRegion` announcement when the window is in front.
- VPN back.
- Error.

## Post-completion

- **Screen reader pass, JAWS then NVDA:**
  - Ctrl+V with a magnet link and with copied files; check where the focus lands.
  - "Paused" is spoken after Ctrl+P, and "Blocked by VPN" after Ctrl+P while blocked.
  - The "VPN lost" toast is read while another app is in front.
  - Every Settings tab.
  - F5 in the Details dialog's Peers list.
  - The list's name is announced.
  - Reaching the tray icon with Windows+B and opening its menu from the keyboard (wxKit's tray window handles only mouse messages, so this may need a wxKit fix).
  - Portable mode's tray balloon notifications are read.
- **Toasts versus Do Not Disturb:** if the "VPN lost" toast is regularly missed, add Refractor back as the setting "Also speak VPN changes through the screen reader", using screen reader backends only.
- **Leak test:** run `docs/leak-testing.md` across the VPN list before the first release.
- **The manual:** write the HTML user manual with the `write-manual` skill, in all six languages, using the glossaries from Task 17. It includes how to forward a port in the router by hand. Then add Help → Manual (F1) and the installer's manual shortcut.
- **Release setup:** Azure Artifact Signing, the winget manifest (`manifests/`), and the GitHub repository with a description and topics. Releases are built and published locally, as with PlanCake.
- **v2: incoming connections:**
  - UPnP and NAT-PMP when the kill switch is off. That means rebuilding the engine whenever the switch is toggled, because factories are fixed when the engine is built.
  - VPN-provider port forwarding while protected: Proton VPN's NAT-PMP through the tunnel, and AirVPN's forwarded ports, reported through `ReportedListenEndPoints`.
- **Feedback upstream:**
  - To wxKit: the gaps hit during this plan (`GetItemData`, `SortItems`, task dialog, tray keyboard access).
  - To MonoTorrent: an engine-level bind-address option would make `Engine/Binding` mostly unnecessary.
- **When MonoTorrent's next stable release ships,** move off the alpha:
  - The settings become records, and `DhtEndPoint` gives way to the shared UDP listener bundle.
  - uTP becomes available through `ListenEndPoints`.
  - Rerun Task 3's tests, the `TorrentState` mapping test, and the leak test.
