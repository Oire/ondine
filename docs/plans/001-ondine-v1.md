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
- [ ] Ctrl+O, dragging files onto the window, and opening a `.torrent` file or magnet link from outside (forwarded to the already running copy) all add torrents the same way
- [ ] The main list shows Name, Status, Progress, Size, Download speed, Upload speed, Seeds, Peers, Time left and Ratio, updates every second without moving the focus or re-sorting under the user, and JAWS reads the focused row
- [ ] Pause/resume (Ctrl+P), remove with or without files (Delete), Details (Enter), and opening the download folder (Ctrl+E) work from the keyboard and from menus, and the user's own actions are announced through `LiveRegion`
- [ ] With the kill switch on, every socket (listener, outgoing peers, DHT, HTTP and UDP trackers, web seeds) is bound to the chosen adapter's address; a test proves that with everything bound to 127.0.0.1, no connection to a non-loopback address can be made
- [ ] With the kill switch on, the engine never starts without the adapter, stops before anything else happens when the adapter's address disappears or changes, resumes only when automatic resume is on, and keeps UPnP, NAT-PMP and local peer discovery off
- [ ] Finished downloads, VPN lost, VPN back and errors raise Windows toasts; each event can be turned off in Settings
- [ ] Settings (General, Connection, VPN protection, Notifications) are saved to `%APPDATA%\Oire\Ondine\settings.json` and survive a missing or damaged file
- [ ] The interface is available in English, Russian, Ukrainian, French, Hebrew and German; Hebrew lays out right to left; no catalog has fuzzy entries or duplicate menu mnemonics
- [ ] The Inno Setup installer registers `.torrent` files and `magnet:` links, creates the Start-menu shortcut toasts need, and builds a portable zip
- [ ] all validation commands pass

## Validation commands

- translations: `./src/Ondine/locale/scripts/Check-Catalogs.ps1` (fails on fuzzy entries; the build embeds catalogs itself)
- build: `dotnet build Ondine.slnx`
- test: `dotnet test --project tests/Ondine.Tests`
- format check: `dotnet format Ondine.slnx --verify-no-changes`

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
- **App constants, logging, exit codes and unhandled-exception handlers:** `C:\repos\oire\winforms-template\src\WinFormsTemplate\Utils\Constants\App.cs`, `Logging.cs`, `ExitCode.cs` and `Program.cs`.
- **JSON settings with a test-friendly path:** `C:\repos\oire\sic\src\Sic\Utils\ConfigSerializer.cs` and `Models\AppConfig.cs`, for System.Text.Json. Add an `OverrideFilePath` hook the way `C:\repos\oire\plan-cake\src\PlanCake\Utils\Config.cs` does.
- **Ctrl+V with text or files:** `C:\repos\oire\sic\src\Sic\MainWindow.cs`, around line 1368 (`Clipboard.ContainsFileDropList`). Ondine's equivalent uses wxKit's `Clipboard.HasFiles`/`GetFiles`/`GetText`.
- **CI workflow:** `C:\repos\oire\plan-cake\.github\workflows\dotnet.yml`, which pins gettext by SHA-256 and runs format, build and test.
- **Translation tests:** `C:\repos\oire\sic\tests\Sic.Tests\TranslationCatalogTests.cs` and `PoCatalog.cs`, which reject fuzzy entries.
- **Checking that every window is covered:** `C:\repos\oire\plan-cake\tests\PlanCake.Tests\MnemonicTests.cs` and `TextDirectionTests.cs`. Each keeps a hand-written list of forms, and a reflection test fails when a window type is missing from it.
- **wxKit's GUI test harness:**
  - `C:\repos\oire\wxkit\tests\WxKit.Tests\Program.cs`: a custom entry point that starts the xunit.v3 runner inside `Application.Run`.
  - `Gui.cs`, `Msaa.cs` and `xunit.runner.json` in the same folder.
  - `C:\repos\oire\wxkit\global.json`, which selects Microsoft.Testing.Platform.
- **Installer:**
  - `C:\repos\oire\plan-cake\installer\`: `plancake.iss`, `Build-Installer.ps1` and `Languages\Custom.<code>.isl`.
  - plan-cake's `InstallerTests`.
- **MonoTorrent's seed-and-leech test on loopback:** `src/Tests/Tests.MonoTorrent.IntegrationTests/IntegrationTests_RealPieceWriter.cs` in the MonoTorrent repository.

### wxKit facts the tasks rely on

- **Threading:** every member must be called on the GUI thread, or it throws. `Application.Post(Action)` marshals work onto it, and `await` resumes there because `Application.Run` installs a `SynchronizationContext`.
- **The list:** `ListView` with `ListCtrlStyle.Report | ListCtrlStyle.Virtual`, `SetItemCount`, and an override of `OnGetItemText(long item, long column)`.
  - **Not bound:** `GetItemData` and `SortItems`. That's why the list runs virtual, from Ondine's own ordered list.
  - **Naming:** a control gets its accessible name from the `StaticText` created just before it, or from `Window.SetAccessibleName(string)`.
- **Dialogs:**
  - There's **no task dialog binding.** Use `MessageDialog` with `SetYesNoCancelLabels`, and check that Escape returns the Cancel id.
  - Settings with tabs: `PropertySheetDialog` with a `Notebook`. The sample is `C:\repos\oire\wxkit\samples\Settings\SettingsDialog.cs`.
- **Tray:** `TaskBarIcon` with `SetIcon(bitmap, tooltip)` and its `Menu` property.
  - Dispose of it, or the app keeps running.
  - Its window handles only mouse messages, so reaching it by keyboard must be checked by hand.
- **Toasts:** `NotificationMessage`, after calling `NotificationMessage.MswUseToasts(shortcutPath, appId)` once. Toasts need a Start-menu shortcut that carries the AppUserModelID.
- **Announcements:** `LiveRegion.Announce(message, AnnouncementPriority)`. It returns false when no UI Automation client is listening.
- **Single instance:** `SingleInstance.Claim(name, args)` returns null when another copy took the arguments. `MessageReceived` delivers them on the GUI thread.
- **Clipboard and drops:**
  - The clipboard: `Clipboard.HasText`/`GetText` and `HasFiles`/`GetFiles`.
  - Dropped files: `Window.DragAcceptFiles(true)` plus the `DropFiles` event.
- **Translations:**
  - Import `using static WxKit.Gettext;` and mark strings with `_`, `_n`, `_p` and `_pn`.
  - Call `Translations.Use(domain, language)` before creating any windows.
  - `<WxKitCatalog Include="locale/<code>/Ondine.po" Language="<code>" />` keeps the Oire layout.
  - `dotnet build -t:WxKitExtract` writes the template catalog.
  - Fuzzy entries are silently left out of the build, not rejected, which is why Ondine has its own check.
- **Right to left:** set `Application.LayoutDirection` after `Translations.Use` and before creating windows. Open windows keep their direction until they're rebuilt.
- **Testing screen reader output:** `AccessibilityInfo.Of(window)` returns the role, name and state from MSAA. It ships in the package and is meant for an app's own tests.
- **Upcoming breaking change:** wxKit 0.2 renames `MenuItem.Checked`/`Enabled` to `IsChecked`/`IsEnabled`, so expect small fixes when upgrading.

### MonoTorrent facts the tasks rely on (3.9.0 alpha)

- **Settings:** `EngineSettingsBuilder` → `ToSettings()`.
  - `ListenEndPoints` (an `IDictionary<string, IPEndPoint>` keyed `"ipv4"`/`"ipv6"`) for the TCP listener; leave out `"ipv6"` when there's no IPv6.
  - `DhtEndPoint` for DHT (null turns DHT off).
  - `AllowPortForwarding` and `AllowLocalPeerDiscovery`.
  - `ClientEngine.UpdateSettingsAsync` rebinds the listeners and leaves running torrents alone.
- **Factories:** `Factories` is immutable and fixed when the `ClientEngine` is built; each `WithXxx` returns a modified copy.
  - **Outgoing peers:** `WithPeerConnectionCreator("ipv4", uri => new SocketPeerConnection(uri, boundConnector))`, where the connector implements `ISocketConnector`. `WithSocketConnectorCreator` does **not** affect peer connections.
  - **HTTP trackers and web seeds:** `WithHttpClientCreator(family => new HttpClient(sharedHandler, disposeHandler: false))`. MonoTorrent disposes the client after every request, so the handler must not go with it.
  - **UDP trackers:** `UdpTrackerConnection` creates an unbound `UdpClient`, so Ondine registers its own copy of that class (MIT) through `WithTrackerCreator("udp", uri => new Tracker(new BoundUdpTrackerConnection(uri)))`.
  - **Removing a scheme:** passing null to `WithPeerConnectionCreator` or `WithTrackerCreator` restores the default instead of removing it. To block a scheme such as `"ipv6"`, register a creator that throws; the engine treats that as an unknown scheme.
  - **Port forwarding and local peer discovery:** besides the settings, register `WithPortForwarderCreator` with a no-op `IPortForwarder` and `WithLocalPeerDiscoveryCreator` with a no-op, so neither can ever start.
- **Test helpers in the package:**
  - `TrackerServer` with `TrackerListenerFactory.CreateUdp(IPAddress.Loopback, port)`. Use UDP: an HTTP listener on 127.0.0.1 may need admin rights on Windows.
  - `TorrentCreator`.
- **Torrent data:**
  - State and progress: `TorrentManager.State`, `Progress`, `Error`.
  - Rates: `Monitor.DownloadRate` and `UploadRate`.
  - Connected seeds and peers: `Peers.Seeds`, `Peers.Leechs`.
  - Swarm totals from scrapes: `TrackerManager.Tiers[i]`.
  - The peer list: `GetPeersAsync()`.
  - Completion shows as the `TorrentStateChanged` event with `NewState == Seeding`.
  - There's no ETA or ratio property; compute both.
- **DNS:** DHT bootstrap routers and tracker hostnames are resolved through the system resolver, so lookups aren't bound. The engine is stopped whenever the VPN is down, so this matters only while protected, and only if the VPN doesn't push its own DNS. The manual and the leak-test document say so.

### Decisions already made (do not revisit)

- **Project layout:** one app project, `src/Ondine/`, and one test project, `tests/Ondine.Tests/`, layered by folder. There is no separate core library project.
  - `Engine/` and `KillSwitch/` never reference wxKit.
  - `Ui/` never touches MonoTorrent types; it only uses `Engine/`'s own records and methods.
  - This keeps a WinForms fallback a `Ui/`-only rewrite.
- **Target:** `net10.0` with `RuntimeIdentifier` `win-x64`, Windows only in v1. Code that only exists on Windows (registry, `NetworkInterface` adapter types) is guarded by `OperatingSystem.IsWindows()` where the analyzer asks for it. Native AOT is off; it's unverified for MonoTorrent.
- **Tests:** a single xunit.v3 test project with AwesomeAssertions, using wxKit's GUI-thread entry point. Plain unit tests live there too.
- **Settings:** JSON (System.Text.Json with a source-generated context) at `%APPDATA%\Oire\Ondine\settings.json`, or `userdata\settings.json` next to the exe in portable mode.
- **Announcements:** Windows toasts for background events, for everyone; `LiveRegion` for in-window feedback on the user's own actions. No Prism or Refractor in v1.
- **Out of scope for v1:**
  - Search, the SOCKS5 proxy mode, Refractor, streaming.
  - Automatic updates (NetSparkle has no wxKit interface).
  - macOS and Linux builds, which would need `SO_BINDTODEVICE`/`IP_BOUND_IF` binding.

## Development approach

- One task at a time; the validation commands pass before the next task starts.
- Code changes come with tests for the new and changed behavior, success and error paths, unless the change is UI-only or the user said to skip tests. Interface tasks still add `AccessibilityInfo` checks for the controls they create.
- A test that cannot pass until a later task is still written now, marked with a comment naming that task.
- Keep backward compatibility unless the user asked for a breaking change. Nothing has shipped yet, so this binds from the first release on.
- When scope changes, update this plan: new tasks get a "➕" prefix, blockers a "⚠️" prefix.
- **Task 3 is a go/no-go gate.** If any kind of traffic in it can't be bound to the chosen address without forking MonoTorrent, stop, mark the task "⚠️", and ask the user before going on.
- **Interface strings:**
  - Every string the user sees goes through `_()` from the start.
  - Messages announced or shown are short sentences in plain language.
  - Status words match the Ondine Web plan: Fetching details, Downloading, Seeding, Paused, Blocked by VPN, Error.
- **Labels:**
  - Every input control gets a visible `StaticText` label created immediately before it.
  - The torrent list also gets `SetAccessibleName`, because screen readers don't take a list's name from a preceding label.
- **Confirmations:** every yes-or-no question closes with Escape meaning No or Cancel.

## Implementation steps

### Task 1: Create the repository skeleton and an empty main window

#### Files
- Create: `.editorconfig`, `.gitattributes`, `.gitignore`, `GitVersion.yml`, `global.json`, `Ondine.slnx`, `LICENSE`, `README.md`, `CHANGELOG.md`, `CLAUDE.md`
- Create: `.github/workflows/dotnet.yml`, `.github/dependabot.yml`, `.github/release.yml`
- Create: `src/Ondine/Ondine.csproj`, `src/Ondine/Program.cs`, `src/Ondine/Ui/MainWindow.cs`
- Create: `src/Ondine/Utils/Constants/App.cs`, `src/Ondine/Utils/Constants/ExitCode.cs`, `src/Ondine/Utils/Logging.cs`

#### Steps
- [ ] Copy the UI-neutral files from `C:\repos\oire\plan-cake`, using plan-cake's versions where they differ from the template:
  - `.editorconfig`: drop the `[*.Designer.cs]` section; keep 4-space indentation.
  - `.gitattributes`, `.gitignore`, `GitVersion.yml`, `.github/dependabot.yml`, `.github/release.yml`.
  - `global.json`: plan-cake's SDK pin plus `"test": { "runner": "Microsoft.Testing.Platform" }`.
  - `LICENSE`: Apache 2.0, copyright Oire Software.
- [ ] Create `src/Ondine/Ondine.csproj` (`WinExe`, `net10.0`, `RuntimeIdentifier` `win-x64`, `RootNamespace` `Oire.Ondine`, `AssemblyName` `ondine`):
  - `Nullable`, `ImplicitUsings`, `TreatWarningsAsErrors`, and `MSBuildTreatWarningsAsErrors` so wxKit's catalog warnings (WXKIT1001–1005) fail the build.
  - GitVersion.MsBuild with `IncludeSourceRevisionInInformationalVersion=false`.
  - `SatelliteResourceLanguages` `en;ru;uk;fr;he;de`.
  - Packages: `WxKit`, `MonoTorrent` pinned to `3.9.0-alpha.unstable.rev0000`, and the template's Serilog packages.
  - `InternalsVisibleTo` `Ondine.Tests`.
  - `PublishAot` false.
- [ ] Port `App.cs` (`Name = "Ondine"`, `DataFolder` `%APPDATA%\Oire\Ondine`, or `userdata\` next to the exe when that folder exists), `ExitCode.cs` and `Logging.cs` from the template.
- [ ] Write `Program.cs` following wxKit's template: the unhandled-exception handlers, `Application.UnhandledException` logged with `Handled`, `Translations.Use("Ondine")`, and `Application.Run` showing an empty `MainWindow` (`Frame` titled "Ondine").
- [ ] Write `Ondine.slnx` with `/src/`, `/tests/` and solution-item folders.
- [ ] Write `.github/workflows/dotnet.yml` from plan-cake's: pinned gettext download, then the validation commands in order.
- [ ] Write a first `README.md` (what Ondine is, building from source, license), `CHANGELOG.md` (Keep a Changelog, an Unreleased section) and `CLAUDE.md` (adapted from plan-cake's, with the accessibility, localization and layering rules from this plan's Context and Development approach).
- [ ] `dotnet build Ondine.slnx` succeeds and the window opens and closes cleanly by hand.

### Task 2: Set up the test project with wxKit's GUI-thread harness

#### Files
- Create: `tests/Ondine.Tests/Ondine.Tests.csproj`, `tests/Ondine.Tests/Program.cs`, `tests/Ondine.Tests/Gui.cs`, `tests/Ondine.Tests/xunit.runner.json`
- Create: `tests/Ondine.Tests/AppConstantsTests.cs`, `tests/Ondine.Tests/MainWindowTests.cs`
- Modify: `Ondine.slnx`

#### Steps
- [ ] Create `Ondine.Tests.csproj` on xunit.v3:
  - `OutputType` `Exe`, `XunitAutoGeneratedEntryPoint` false, same target and runtime as the app.
  - Packages: AwesomeAssertions, coverlet.collector.
  - A project reference to `src/Ondine`.
- [ ] Copy `Program.cs` and `Gui.cs` from `C:\repos\oire\wxkit\tests\WxKit.Tests\`, cut down to what an application needs:
  - The runner starts inside `Application.Run`.
  - `Gui.Run`/`Gui.WithFrame` run test bodies on the GUI thread.
  - Unhandled exceptions are collected.
- [ ] Add `xunit.runner.json` with `parallelizeTestCollections` false.
- [ ] tests for `App`: the data folder is `%APPDATA%\Oire\Ondine` normally and `userdata\` in portable mode; the settings path is inside it.
- [ ] GUI test: `MainWindow` builds on the GUI thread, its `AccessibilityInfo` name is "Ondine", and disposing it raises no unhandled exception.
- [ ] `dotnet test --project tests/Ondine.Tests` passes locally, and CI runs it.

### Task 3: Bind every engine socket to one address (go/no-go)

#### Files
- Create: `src/Ondine/Engine/Binding/BindAddress.cs`
- Create: `src/Ondine/Engine/Binding/BoundSocketConnector.cs`
- Create: `src/Ondine/Engine/Binding/BoundHttpHandler.cs`
- Create: `src/Ondine/Engine/Binding/BoundUdpTrackerConnection.cs`
- Create: `src/Ondine/Engine/Binding/NullPortForwarder.cs`, `src/Ondine/Engine/Binding/NullLocalPeerDiscovery.cs`
- Create: `src/Ondine/Engine/EngineBuilder.cs`
- Create: `THIRD-PARTY-NOTICES.txt`
- Create: `tests/Ondine.Tests/Engine/BindingTests.cs`

#### Steps
- [ ] Write `BindAddress`: a thread-safe holder of the current IPv4 address and optional IPv6 address. Kill switch off means "any address". `Current` throws `BindingUnavailableException` while blocked, so every connector fails closed.
- [ ] Write the three bound connectors, each reading `BindAddress` on every connection:
  - `BoundSocketConnector` (`ISocketConnector`): create the socket, `Bind(new IPEndPoint(address, 0))`, then connect.
  - `BoundHttpHandler`: one shared `SocketsHttpHandler` whose `ConnectCallback` binds before connecting.
  - `BoundUdpTrackerConnection`: a copy of MonoTorrent's `UdpTrackerConnection` from tag `release-v3.9.0-alpha-0000`, changed to `new UdpClient(new IPEndPoint(address, 0))`. Credit MonoTorrent (MIT) in `THIRD-PARTY-NOTICES.txt` and in a header comment.
- [ ] Write `EngineBuilder`, which creates `EngineSettings` and `Factories` from `BindAddress` and the connection settings:
  - `ListenEndPoints` and `DhtEndPoint` on the bound address, with no `"ipv6"` entry when there's no IPv6 address.
  - `"ipv4"` peer creator using `BoundSocketConnector`; `"ipv6"` throwing when there's no IPv6.
  - `WithHttpClientCreator(family => new HttpClient(handler, disposeHandler: false))`, the UDP tracker creator, and the null port forwarder and local peer discovery.
  - `AllowPortForwarding` and `AllowLocalPeerDiscovery` false while the kill switch is on.
  - `ToListenSettings(address)` for rebinding later through `UpdateSettingsAsync`.
- [ ] tests, everything bound to `127.0.0.1`: connecting to `192.0.2.1` (a TEST-NET address) fails through each path:
  - `BoundSocketConnector`.
  - An `HttpClient` from the factory.
  - `BoundUdpTrackerConnection`.
  - Every socket that does open reports `127.0.0.1` as its local address.
- [ ] tests for the engine settings and the blocked state:
  - While `BindAddress` is blocked, all three connectors throw before opening a socket.
  - The engine settings have no IPv6 entries when there's no IPv6 address.
  - Port forwarding and local peer discovery are off, and the `"ipv6"` scheme is refused.
- [ ] If any path can't be bound without forking, stop here: mark this task "⚠️" and ask the user. Otherwise the validation commands pass.

### Task 4: Wrap MonoTorrent in a torrent service with Ondine's own records

#### Files
- Create: `src/Ondine/Engine/TorrentService.cs`, `src/Ondine/Engine/TorrentInfo.cs`, `src/Ondine/Engine/TorrentStatus.cs`, `src/Ondine/Engine/AddResult.cs`
- Create: `tests/Ondine.Tests/Engine/TorrentServiceTests.cs`, `tests/Ondine.Tests/Engine/TorrentInfoMappingTests.cs`

#### Steps
- [ ] Define the records `Ui/` will see; nothing outside `Engine/` touches MonoTorrent types:
  - `TorrentInfo`: Id (info hash as hex), Name, Status, Progress, Size, DownloadRate, UploadRate, SeedsConnected, SeedsTotal, PeersConnected, PeersTotal, TimeLeft, Ratio, SavePath, ErrorText.
  - `TorrentStatus`: FetchingDetails, Downloading, Seeding, Paused, BlockedByVpn, Error.
  - `AddResult`: Added, AlreadyPresent, Invalid, each with the Id or a reason.
- [ ] Write `TorrentService` over a `ClientEngine` created by `EngineBuilder`:
  - Adding: `AddMagnetAsync(string uri, string folder)` and `AddTorrentFileAsync(string path, string folder)`, detecting duplicates by info hash.
  - `PauseAsync`, `ResumeAsync`, `RemoveAsync(id, deleteFiles)`, `PauseAllAsync`, `ResumeAllAsync`.
  - `GetSnapshot()` returns the list in the order torrents were added.
  - Events: `TorrentAdded`, `TorrentFinished` (state changes to Seeding after downloading) and `TorrentFailed`.
- [ ] Map MonoTorrent's states to `TorrentStatus` in one function:
  - `Metadata` → FetchingDetails.
  - `Downloading` and `Hashing` → Downloading.
  - `Seeding` → Seeding.
  - `Stopped`/`Paused` → Paused, or BlockedByVpn when the kill switch stopped it.
  - `Error` → Error, with a readable reason.
  - ETA = remaining bytes divided by the download rate (unknown when the rate is 0); ratio = bytes sent divided by size.
- [ ] Handle errors per torrent:
  - A write failure (disk full, missing folder) stops only that torrent, with the reason in `ErrorText`.
  - An invalid magnet link or a broken `.torrent` returns `AddResult.Invalid` with a reason, never an exception.
- [ ] tests for the state mapping, ETA and ratio (zero rate, finished, zero size), and duplicate detection.
- [ ] tests for invalid magnet links, broken files and a missing folder.

### Task 5: Persist torrents, enforce the seeding goal, and prove a real download

#### Files
- Create: `src/Ondine/Engine/TorrentStore.cs`
- Create: `src/Ondine/Engine/SeedingGoal.cs`
- Modify: `src/Ondine/Engine/TorrentService.cs`
- Create: `tests/Ondine.Tests/Engine/TorrentStoreTests.cs`, `tests/Ondine.Tests/Engine/SeedingGoalTests.cs`, `tests/Ondine.Tests/Engine/LoopbackDownloadTests.cs`

#### Steps
- [ ] Write `TorrentStore`, saved in the data folder:
  - The torrent list (`torrents.json`: Id, source magnet link or stored `.torrent` copy, save folder, paused, added date).
  - MonoTorrent's cache folder (`cache\`) for metadata and fast-resume data.
  - Write through a temporary file. A damaged list is logged, kept as `torrents.json.bak`, and replaced by an empty one.
- [ ] Restore the list on start and save it on every add, remove, pause or resume, and on exit.
- [ ] Write `SeedingGoal` (stop at a ratio, after a time, or never). `TorrentService` checks it once a minute and stops the torrent with the status Paused when the goal is reached.
- [ ] tests for `TorrentStore`: round trip, damaged file, and a missing `.torrent` copy (that entry is skipped and logged).
- [ ] tests for `SeedingGoal`: each kind, and the boundaries.
- [ ] Integration test, after MonoTorrent's `IntegrationTests_RealPieceWriter.cs`:
  - `TorrentCreator` makes a small torrent.
  - `TrackerServer` runs on `TrackerListenerFactory.CreateUdp(IPAddress.Loopback, port)`.
  - Two `TorrentService` instances bound to 127.0.0.1, each with DHT off and its own temp folder. One seeds and the other downloads to completion.
  - `TorrentFinished` fires, and the files match.

### Task 6: Settings service with JSON storage

#### Files
- Create: `src/Ondine/Services/Settings.cs`, `src/Ondine/Services/SettingsStore.cs`, `src/Ondine/Services/SettingsJsonContext.cs`
- Create: `tests/Ondine.Tests/Services/SettingsStoreTests.cs`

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
- [ ] tests: round trip, missing file, damaged file, missing properties, and unknown properties.

### Task 7: The kill switch

#### Files
- Create: `src/Ondine/KillSwitch/AdapterInfo.cs`, `src/Ondine/KillSwitch/INetworkSource.cs`, `src/Ondine/KillSwitch/WindowsNetworkSource.cs`
- Create: `src/Ondine/KillSwitch/AdapterMatcher.cs`, `src/Ondine/KillSwitch/KillSwitch.cs`, `src/Ondine/KillSwitch/KillSwitchState.cs`
- Create: `src/Ondine/Engine/IEngineControl.cs`
- Modify: `src/Ondine/Engine/TorrentService.cs`
- Create: `tests/Ondine.Tests/KillSwitch/KillSwitchTests.cs`, `tests/Ondine.Tests/KillSwitch/AdapterMatcherTests.cs`, `tests/Ondine.Tests/KillSwitch/FakeNetworkSource.cs`

#### Steps
- [ ] Write the adapter side:
  - `AdapterInfo` (Name, Id, Description, Kind, IsUp, IPv4, IPv6).
  - `INetworkSource` (`GetAdapters()`, `Changed` event).
  - `WindowsNetworkSource`, built on `NetworkInterface.GetAllNetworkInterfaces()`, `NetworkChange.NetworkAddressChanged` and `NetworkAvailabilityChanged`. Loopback and adapters that are down are listed but marked.
- [ ] Write `AdapterMatcher`: an exact name match first, then the stored Id. The built-in Windows VPN's PPP adapters can get a new Id on each connection; the name stays the same.
- [ ] Write `IEngineControl`, implemented by `TorrentService`: `StopForBlockAsync()`, `RebindAsync(IPAddress v4, IPAddress? v6)`, `ResumeAfterBlockAsync()`. `TorrentService` remembers which torrents it paused because of a block, so the status reads Blocked by VPN and only those torrents resume.
- [ ] Write `KillSwitch`, with states Off, Protected and Blocked plus a reason:
  - **When to check:** `Evaluate()` runs on every `Changed` event and on a 2-second timer, serialized so two checks never overlap.
  - **Losing the adapter:** if its address disappears or changes, set `BindAddress` to blocked and call `StopForBlockAsync()` **first**, then rebind if a new address exists.
  - **Getting it back:** set `BindAddress`, call `RebindAsync`, and call `ResumeAfterBlockAsync()` only when automatic resume is on; otherwise stay Protected with those torrents paused.
  - **Startup:** the engine is not started until the first check returns Protected.
  - **Binding failure:** stay Blocked, with the exception's message as the reason.
  - Raise `StateChanged`.
- [ ] tests with `FakeNetworkSource` and a recording `IEngineControl`:
  - Stop happens before anything else when the address disappears or changes.
  - The engine never starts without the adapter.
  - Resume happens only with automatic resume on, and only for the torrents the block paused.
  - Port forwarding and local peer discovery stay off while on.
  - Turning the switch off restores "any address".
  - Overlapping events cause a single stop.
- [ ] tests for `AdapterMatcher`: name match, Id fallback, the PPP case with a new Id, no match.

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
- [ ] Write `Instance`, around wxKit's `SingleInstance.Claim("Oire.Ondine", args)`:
  - The second copy forwards its arguments and exits with `ExitCode.Success`.
  - The first copy's `MessageReceived` handler parses the arguments and adds the torrents, then brings the window to the front.
- [ ] Write `Autostart`: the `HKCU\Software\Microsoft\Windows\CurrentVersion\Run` value `Ondine` = `"<exe>" --minimized`, written or removed to match the setting. `--minimized` starts in the tray when close to tray is on, otherwise minimized.
- [ ] tests for `InputParser`: one magnet link, several links, text with no magnet link, a mixed file list, `.torrent` names in upper case, an empty clipboard.
- [ ] tests for `Autostart` against a test registry key: write, remove, and an exe path that contains spaces.

### Task 9: Localization pipeline and language switching

#### Files
- Create: `src/Ondine/locale/Ondine.pot`, `src/Ondine/locale/{ru,uk,fr,he,de}/Ondine.po`
- Create: `src/Ondine/locale/scripts/Check-Catalogs.ps1`, `src/Ondine/locale/README.md`
- Create: `src/Ondine/Utils/LanguageList.cs`
- Modify: `src/Ondine/Ondine.csproj`, `src/Ondine/Program.cs`, `.github/workflows/dotnet.yml`
- Create: `tests/Ondine.Tests/Localization/TranslationCatalogTests.cs`, `tests/Ondine.Tests/Localization/PoCatalog.cs`, `tests/Ondine.Tests/Localization/LanguageListTests.cs`

#### Steps
- [ ] In the project file:
  - `WxKitPoDirectory`/`WxKitTranslationTemplate` set to `locale` and `locale/Ondine.pot`.
  - One `WxKitCatalog` item per language (`locale/<code>/Ondine.po`).
  - Empty catalogs made with `msginit`. They're filled in Task 17.
- [ ] Write `LanguageList` (the supported codes en, ru, uk, fr, he, de and their native names via `LanguageInfo.Find`).
- [ ] In `Program.cs`, before any window is created:
  - Call `Translations.Use("Ondine", language)` with the settings value ("System" → null).
  - Set `Application.LayoutDirection` from the language.
  - Call `UILocale.UseDefault()`.
- [ ] Write `Check-Catalogs.ps1`, which fails on any fuzzy entry and on a `.po` missing for a supported language. Add it to CI before the build. Write `locale/README.md` covering extracting (`dotnet build -t:WxKitExtract`), updating (`-t:WxKitUpdateCatalogs`), adding a language, and the «папка» rule for Ukrainian.
- [ ] tests, after sic's `TranslationCatalogTests`: no fuzzy entries; every supported language has a catalog; `msgid`s with `&` keep exactly one `&` in their `msgstr`.
- [ ] tests for `LanguageList`.

### Task 10: The main window and the torrent list

#### Files
- Create: `src/Ondine/Ui/TorrentListModel.cs`, `src/Ondine/Ui/TorrentListView.cs`, `src/Ondine/Ui/Formatting.cs`, `src/Ondine/Ui/Columns.cs`, `src/Ondine/Ui/StatusBarText.cs`
- Modify: `src/Ondine/Ui/MainWindow.cs`
- Create: `tests/Ondine.Tests/Ui/TorrentListModelTests.cs`, `tests/Ondine.Tests/Ui/FormattingTests.cs`, `tests/Ondine.Tests/Ui/MainWindowTests.cs`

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
- [ ] Give `MainWindow` its status bar and menus:
  - The status bar shows the VPN state, total speeds and counts (`StatusBarText`), plus a `LiveRegion` for announcements.
  - **File:** Add from clipboard (Ctrl+V), Open torrent file… (Ctrl+O), Settings… (Ctrl+,), Exit.
  - **Torrent:** Pause or resume (Ctrl+P), Remove… (Delete), Details… (Enter), Open download folder (Ctrl+E), Pause all, Resume all.
  - **View:** a Sort by submenu.
  - **Help:** Manual (F1), About.
  - The Torrent menu items are wired in Tasks 11 and 12.
- [ ] tests for `TorrentListModel`: focus survives value changes, no automatic re-sort, explicit re-sort, removing the focused torrent, an empty list.
- [ ] tests for `Formatting`: units, zero values, unknown time left, French and Hebrew cultures.
- [ ] GUI tests:
  - The list's `AccessibilityInfo` role is a list and its name is "Torrents".
  - The headings follow `Settings.View`.
  - Every menu item has a mnemonic, with no duplicates per menu level.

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
  - **Other programs:** arguments forwarded by `Instance`.
- [ ] After adding:
  - Focus and select the first added torrent.
  - Announce through `LiveRegion` (medium priority) with `_n`: "Added 3 torrents", "Already in the list: <name>", "2 items were not torrents and were skipped".
  - For invalid input, show a `MessageDialog` with the reason, and still add the valid ones.
- [ ] Write `AddTorrentDialog`, shown only when "Ask where to save and which files" is on:
  - Fields: a save folder (`DirPickerCtrl` or a text field with a Browse… button), and, for `.torrent` files, a checkable `ListView` of the files with sizes.
  - Magnet links show only the folder, because their file list isn't known until the metadata arrives.
  - OK and Cancel; Escape cancels.
- [ ] tests for `AddFlow`: all added, a mixture with duplicates and invalid items, nothing usable, and the focus target.
- [ ] GUI tests for `AddTorrentDialog`: every field has a label and an accessible name, and Escape maps to Cancel.

### Task 12: Pause, resume, remove, open the folder, and the context menu

#### Files
- Create: `src/Ondine/Ui/RemoveConfirmation.cs`
- Modify: `src/Ondine/Ui/MainWindow.cs`
- Create: `tests/Ondine.Tests/Ui/RemoveConfirmationTests.cs`

#### Steps
- [ ] **Pause or resume (Ctrl+P):** toggles the selected torrents and announces "Paused <name>", "Resumed <name>" or, for several, "Paused 3 torrents" (medium priority). Pause all and Resume all announce the same way.
- [ ] **Remove (Delete):** `RemoveConfirmation` builds a `MessageDialog` with `YesNoCancel`. `SetYesNoCancelLabels` gives "&Remove, keep files", "Remove and &delete files" and "Cancel", and the default button is the one that keeps the files. Escape and the close button mean Cancel. The result is mapped to an enum and passed to `RemoveAsync`.
- [ ] **Open download folder (Ctrl+E):** `Desktop.Open(folder)`. A missing folder shows an error.
- [ ] **Context menu:** the context menu key and right-click (the `ContextMenu` event) open a popup with the Torrent menu's items, positioned at the focused row.
- [ ] tests for `RemoveConfirmation`: the button ids map to Keep, Delete and Cancel, and Escape gives Cancel. Build the dialog on the GUI thread; don't show it.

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
- [ ] Open it with Enter or by double-clicking a row; the title is the torrent's name.
- [ ] tests for `TorrentDetails` mapping, with no peers and no trackers.
- [ ] GUI tests:
  - The three tab names.
  - The two lists have names ("Files", "Peers").
  - Every General field has a label.
  - Escape closes.

### Task 14: The Settings dialog

#### Files
- Create: `src/Ondine/Ui/SettingsDialog.cs`, `src/Ondine/Ui/Settings/GeneralPage.cs`, `src/Ondine/Ui/Settings/ConnectionPage.cs`, `src/Ondine/Ui/Settings/VpnPage.cs`, `src/Ondine/Ui/Settings/NotificationsPage.cs`
- Modify: `src/Ondine/Ui/MainWindow.cs`, `src/Ondine/Program.cs`
- Create: `tests/Ondine.Tests/Ui/SettingsDialogTests.cs`

#### Steps
- [ ] Write `SettingsDialog`, a `PropertySheetDialog` after wxKit's `samples/Settings/SettingsDialog.cs`:
  - OK, Cancel, Apply; Escape cancels.
  - Each page reads from a copy of `Settings` and writes back only on OK or Apply.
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
  - Applying the switch hands the new settings to `KillSwitch`.
- [ ] **Notifications page:** a checkbox for each event (download finished, VPN lost, VPN back, errors), and whether toasts are shown.
- [ ] GUI tests:
  - Every input on every page has a label and an accessible name.
  - The tab names.
  - Escape cancels without saving.
  - Validation rejects an out-of-range port.

### Task 15: Tray icon, toasts and announcement routing

#### Files
- Create: `src/Ondine/Ui/TrayIcon.cs`, `src/Ondine/Ui/Notifier.cs`, `src/Ondine/Services/NotificationRules.cs`, `src/Ondine/Ui/FirstRunPrompt.cs`
- Modify: `src/Ondine/Ui/MainWindow.cs`, `src/Ondine/Program.cs`
- Create: `tests/Ondine.Tests/Services/NotificationRulesTests.cs`

#### Steps
- [ ] Write `NotificationRules`, plain logic that decides for each event whether to show a toast, using the settings and the event kind:
  - Background events: finished, VPN lost, VPN back, error.
  - User-action feedback always goes to `LiveRegion` and never to a toast.
- [ ] Write `Notifier`:
  - Toasts: `NotificationMessage.MswUseToasts(shortcutPath, "Oire.Ondine")` once at startup, then disposable `NotificationMessage`s for toasts. "VPN lost" gets the warning icon.
  - In-window feedback goes through `LiveRegion`: high priority for VPN lost, medium otherwise.
  - Every kill switch change also updates the status bar.
- [ ] Write `TrayIcon` (`TaskBarIcon`):
  - Menu: Show, Pause all, Resume all, Exit.
  - The tooltip reads "Ondine: <VPN state>, <n> downloading".
  - A double click shows the window.
  - When "close to tray" is on, closing the window hides it to the tray.
  - The icon is disposed on exit.
- [ ] Write `FirstRunPrompt`: on the first start, a `MessageDialog` explains the kill switch in two sentences and offers "Set up VPN protection" (opens the VPN page of Settings) or "Not now". The answer is recorded in settings; Escape means "Not now".
- [ ] tests for `NotificationRules`: each event with toasts on and off, and each event turned off on its own.

### Task 16: Coverage tests for every window: mnemonics, labels and right-to-left

#### Files
- Create: `tests/Ondine.Tests/Ui/WindowCatalog.cs`, `tests/Ondine.Tests/Ui/MnemonicTests.cs`, `tests/Ondine.Tests/Ui/LabelTests.cs`, `tests/Ondine.Tests/Ui/TextDirectionTests.cs`

#### Steps
- [ ] Write `WindowCatalog`: a hand-written list that builds every window, with `MainWindow`, `AddTorrentDialog`, `DetailsDialog`, `SettingsDialog` and the `RemoveConfirmation` and `FirstRunPrompt` dialogs. A reflection test compares it with every non-abstract `Frame` and `Dialog` subclass in the Ondine assembly and fails when one is missing, as plan-cake's `MnemonicTests` does.
- [ ] `MnemonicTests`, in every language in `LanguageList`:
  - No duplicate `&` letter in any menu level, or among the labels, buttons and checkboxes of one window or page.
  - Every button and checkbox has a mnemonic.
- [ ] `LabelTests`: every text field, choice, spin control and list in every window has a non-empty accessible name.
- [ ] `TextDirectionTests`: in Hebrew every window's `LayoutDirection` is right to left, and in English left to right.
- [ ] All of these run in the GUI harness.

### Task 17: Translate the interface

#### Files
- Modify: `src/Ondine/locale/Ondine.pot`, `src/Ondine/locale/{ru,uk,fr,he,de}/Ondine.po`

#### Steps
- [ ] Regenerate the template with `dotnet build -t:WxKitExtract` and merge it into every catalog with `-t:WxKitUpdateCatalogs`.
- [ ] Translate Russian, Ukrainian (with «папка», never «тека»), French, Hebrew and German in full:
  - Keep `{0}` placeholders and `\t` shortcuts.
  - Choose mnemonics that don't collide.
  - Use the plural forms from each catalog's header.
- [ ] Write a glossary at `src/Ondine/help/glossaries/<code>.json` for the fixed terms (torrent, seed, peer, magnet link, kill switch, adapter, Blocked by VPN), for the manual to use later.
- [ ] `Check-Catalogs.ps1`, `MnemonicTests` and the build pass with no WXKIT warnings.

### Task 18: Installer, file associations and the toast shortcut

#### Files
- Create: `installer/ondine.iss`, `installer/Build-Installer.ps1`, `installer/build-installer.bat`, `installer/signing.example.json`, `installer/CodeDependencies.iss`
- Create: `installer/Languages/Custom.{en,ru,uk,fr,he,de}.isl`
- Create: `tests/Ondine.Tests/InstallerTests.cs`

#### Steps
- [ ] Adapt plan-cake's installer files:
  - A new permanent `AppId`; `DefaultDirName={autopf}\Oire\Ondine`.
  - The .NET 10 Desktop Runtime dependency only; there's no WebView2.
  - The `[Files]` list matching `$ShippedItems` in `Build-Installer.ps1`, including wxKit's native libraries next to the exe.
  - A portable zip with an empty `userdata\` folder, and signing through the same Azure setup.
- [ ] Create the Start-menu shortcut with `AppUserModelID: "Oire.Ondine"` in `[Icons]`. Toasts need it, and it must match `MswUseToasts`.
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
  - The AppUserModelID in the `.iss` equals the one used in code.

### Task 19: Update documentation

#### Files
- Modify: `README.md`, `CLAUDE.md`, `CHANGELOG.md`
- Create: `docs/leak-testing.md`

#### Steps
- [ ] README:
  - What Ondine is and isn't.
  - Installing, and making Ondine the handler for `.torrent` and `magnet:` in Default apps.
  - The kill switch in plain words: which VPNs work, TUN mode for proxy-based tools, the DNS caveat, and that PPTP is cryptographically broken.
  - Keyboard shortcuts.
  - Building from source, including gettext.
  - License.
- [ ] `CLAUDE.md`:
  - The layering rule (`Ui/` vs `Engine/` and `KillSwitch/`).
  - Kill switch rules: stop first, fail closed, every new socket path goes through `Engine/Binding`, and Task 3's tests must stay.
  - The wxKit gotchas from this plan's Context: no `GetItemData`/`SortItems`, no task dialog, the GUI-thread rule, and the toast shortcut.
  - The MonoTorrent pin and what to check when moving it: settings API, `DhtEndPoint` and the UDP tracker copy.
  - Localization rules.
- [ ] `docs/leak-testing.md`, the manual release check:
  - **Capture:** `pktmon` on the physical adapter, filtered to Ondine's port, plus ipleak.net's torrent detection magnet link.
  - **VPNs:** WireGuard, OpenVPN, a Windows built-in VPN (IKEv2 or SSTP, plus PPTP), AmneziaWG, and sing-box or v2rayN in TUN mode.
  - **Cases:** disconnecting mid-download, reconnecting with a new IP, sleep and wake, switching Wi-Fi, and starting before the VPN.
  - **Passing:** no BitTorrent packets on the physical adapter, and ipleak.net never shows the real IP.
- [ ] `CHANGELOG.md`: an Unreleased entry listing v1's features.

## Technical details

### Folder layout

```
src/Ondine/
  Program.cs
  Engine/          TorrentService, TorrentInfo, TorrentStatus, AddResult, TorrentStore,
                   SeedingGoal, TorrentDetails, IEngineControl, EngineBuilder
  Engine/Binding/  BindAddress, BoundSocketConnector, BoundHttpHandler,
                   BoundUdpTrackerConnection, NullPortForwarder, NullLocalPeerDiscovery
  KillSwitch/      AdapterInfo, INetworkSource, WindowsNetworkSource, AdapterMatcher,
                   KillSwitch, KillSwitchState
  Services/        Settings, SettingsStore, SettingsJsonContext, AddRequest, InputParser,
                   Instance, Autostart, NotificationRules
  Ui/              MainWindow, TorrentListView, TorrentListModel, Columns, Formatting,
                   StatusBarText, AddFlow, AddTorrentDialog, RemoveConfirmation,
                   DetailsDialog, SettingsDialog, Settings/*Page, TrayIcon, Notifier,
                   FirstRunPrompt
  Utils/           Constants/App, Constants/ExitCode, Logging, LanguageList
  locale/          Ondine.pot, <code>/Ondine.po, scripts/Check-Catalogs.ps1
  help/            glossaries/ (the manual comes later, see Post-completion)
tests/Ondine.Tests/  Program.cs, Gui.cs, plus folders mirroring src
installer/
docs/plans/, docs/leak-testing.md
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

### Kill switch flow

Each `Evaluate()` runs on an adapter change event or the 2-second timer, never two at once.
- **Switch off:** `BindAddress` is set to "any", and the state is Off.
- **Adapter missing or has no IPv4 address:**
  - If the engine was running or bound, `BindAddress` is set to blocked first, then `StopForBlockAsync()` runs.
  - The state becomes Blocked, with the reason "<adapter> is not connected".
- **Adapter present, address unchanged:** nothing happens; the state stays Protected.
- **Adapter present, address new or changed:**
  - If an earlier address was bound, `BindAddress` is set to blocked and `StopForBlockAsync()` runs first.
  - Then `BindAddress` is set to the new address and `RebindAsync(v4, v6)` runs. If that throws, the state becomes Blocked with the exception's message, and the evaluation stops.
  - The engine starts if it hasn't yet.
  - `ResumeAfterBlockAsync()` runs if automatic resume is on, or on the very first start.
  - The state becomes Protected.

`StateChanged` goes to `Notifier` (a toast, a `LiveRegion` announcement and the status bar) and to `TrayIcon` (the tooltip).

### Status mapping

From MonoTorrent's `TorrentState` to Ondine's status:
- `Metadata` → FetchingDetails.
- `Hashing`, `Downloading` and `Starting` → Downloading.
- `Seeding` → Seeding.
- `Stopped`, `Stopping` and `Paused` → Paused, or BlockedByVpn when it's in the kill switch's paused set.
- `Error` → Error, with `ErrorText` from `Error.Exception.Message` in plain words. "Disk full" and "Folder not found" are recognized from the exception types.

### Announcements

User actions go to `LiveRegion`:
- Medium priority: added (with `_n`), already in the list, skipped items, paused, resumed, removed, and peers refreshed.

Background events go to toasts (when on) and the status bar:
- Download finished.
- VPN lost: the warning icon, and a high-priority `LiveRegion` announcement when the window is in front.
- VPN back.
- Error.

## Post-completion

- **Screen reader pass, JAWS then NVDA:**
  - Ctrl+V with a magnet link and with copied files; check where the focus lands.
  - "Paused" is spoken after Ctrl+P.
  - The "VPN lost" toast is read while another app is in front.
  - Every Settings tab.
  - F5 in the Details dialog's Peers list.
  - The list's name is announced.
  - Reaching the tray icon with Windows+B and opening its menu from the keyboard (wxKit's tray window handles only mouse messages, so this may need a wxKit fix).
- **Toasts versus Do Not Disturb:** if the "VPN lost" toast is regularly missed, add Refractor back as the setting "Also speak VPN changes through the screen reader", using screen reader backends only.
- **Leak test:** run `docs/leak-testing.md` across the VPN list before the first release.
- **The manual:** write the HTML user manual with the `write-manual` skill, in all six languages, using the glossaries from Task 17. Add F1 and the installer's manual shortcut once it exists.
- **Release setup:** Azure Artifact Signing, the winget manifest (`manifests/`), and the GitHub repository with a description and topics.
- **Feedback upstream:**
  - To wxKit: the gaps hit during this plan (`GetItemData`, `SortItems`, task dialog, tray keyboard access).
  - To MonoTorrent: an engine-level bind-address option would make `Engine/Binding` mostly unnecessary.
- **When MonoTorrent's next stable release ships,** move off the alpha:
  - The settings become records, and `DhtEndPoint` gives way to the shared UDP listener bundle.
  - uTP becomes available through `ListenEndPoints`.
  - Rerun Task 3's tests and the leak test.
