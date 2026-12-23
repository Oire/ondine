# Ondine v1: an accessible BitTorrent client with a VPN kill switch

## Overview

Ondine is a deliberately simple BitTorrent client for Windows, built to be fully accessible
(WCAG 2.2 AA, read through WCAG2ICT) with JAWS and NVDA. Version 1 does one thing: you paste a
magnet link or open a `.torrent` file, it downloads, shows seeds and peers, and then seeds. There
is no streaming, no media playback, and no search.

What sets it apart is the **VPN kill switch**, for people who want their torrent traffic to go
only through their VPN, for privacy. The user picks a network adapter (any VPN that appears as an
adapter: WireGuard, AmneziaWG, OpenVPN, the VPN built into Windows, Xray/sing-box/v2rayN/Hiddify in
TUN mode, Outline). Every socket the engine opens is bound to that adapter's address, so when the
VPN drops, the address disappears and nothing can leave through the normal connection. On top of
that, Ondine watches the adapter and stops the engine the moment the address goes or changes, and
never starts the engine without it. The switch is off by default; a first-run prompt offers it.

The repository is empty apart from this plan. The app follows Oire's house conventions as
[PlanCake](https://github.com/Oire/plan-cake) and [SIC!](https://github.com/Oire/sic) apply them,
except that the interface is built with **[wxKit](https://github.com/trypsynth/wxkit)** (.NET
bindings to wxWidgets) instead of WinForms, and the engine is **MonoTorrent**. Ondine is open source
under Apache 2.0. A sister project, [Ondine Web](https://github.com/Oire/ondine-web), has its own
plan and shares no code.

## Done when

- [x] Pressing Ctrl+V in the main window with a magnet link, or with `.torrent` files copied in Explorer, adds them; they download into the default folder and then seed, and the focus lands on the new row
- [x] With the kill switch off (the default), torrents start downloading as soon as they are added, with no VPN configured
  - Checked in Task 22: the default is off (`SettingsServiceTests`), `KillSwitchServiceTests.Off_StartsTheEngineAtOnceOnAnyAddress`, and added torrents start and download on a real engine (`TorrentServiceTests`, `LoopbackDownloadTests`). A real magnet link in the installed app is part of the Post-completion screen reader pass.
- [x] Ctrl+O, dragging files onto the window, and opening a `.torrent` file or magnet link from outside (forwarded to the already running copy) all add torrents the same way
- [ ] The main list shows Name, Status, Progress, Size, Download speed, Upload speed, Seeds, Peers, Time left and Ratio, updates every second without moving the focus or re-sorting under the user, and JAWS reads the focused row
- [x] Pause/resume (Ctrl+P), remove with or without files (Delete), Details (Enter on a row), and opening the download folder (Ctrl+E) work from the keyboard and from menus, and the user's own actions are announced through `LiveRegion`
- [x] With the kill switch on, every socket (listener, outgoing peers, DHT, HTTP and UDP trackers, web seeds) is bound to the chosen adapter's address. Tests prove it two ways: loopback test servers record the source address of every TCP, HTTP and UDP connection the engine's connectors make, and a socket bound to 127.0.0.1 can't reach one of the machine's own non-loopback addresses, while an unbound socket can
- [ ] With the kill switch on, the engine never starts without the adapter and stops before anything else happens when the adapter's address disappears or changes. Torrents paused by a block resume by themselves only when automatic resume is on. Resume is refused while blocked, with the announcement "Resume blocked, your VPN is off"
- [x] UPnP, NAT-PMP and local peer discovery are always off in v1, whatever the kill switch setting
- [x] With the kill switch on and the VPN not connected, nothing listens and nothing is sent: the engine has no listener and no DHT, and torrents added in that state wait as Blocked by VPN
- [x] With "Reserve disk space when adding" on (the default), a torrent bigger than the free space on its drive is refused when it's added, with a message giving both sizes; a magnet link is checked when its details arrive, and stopped with the error "Not enough disk space" if it doesn't fit, which survives a restart. The files are preallocated
  - Checked in Task 22: refusal with both sizes (`DiskSpaceCheckerTests`, `AddFlowTests`, `MainWindowAddTests`), the magnet check on arrival (`TorrentServiceTests`), the error surviving a restart (`TorrentStorageServiceTests.TheService_ANoSpaceErrorSurvivesARestart_SoTheTorrentDoesNotStart`), and preallocation since the `FileCreatingPieceWriter` fix (`FileCreatingPieceWriterTests`, `EngineBuilderTests.Build_PreallocatesFilesOnlyWithReserveDiskSpaceOn`, the loopback download's files not sparse).
- [x] "Maximum active downloads" and "Maximum active seeds" (0 = no limit, the default) keep the rest Queued, and a queued torrent starts as soon as a slot frees up
- [ ] With "Pause on metered networks" on (the default), torrents pause while Windows reports the connection as metered and resume when it isn't; the user can still resume one by hand
  - Covered by `MeteredNetworkServiceTests` over a fake cost source; a real metered connection is in Post-completion (Done when: metered networks).
- [x] View → Show filters the list (All, Downloading, Seeding, Paused, With errors); the choice is remembered, and the list's name and the status bar say what's shown
- [x] Ratio and seeding time survive a restart, and restarting doesn't announce "finished" for torrents that were already seeding
- [x] Finished downloads, VPN lost, VPN back and errors raise Windows toasts and play Ondine's own sounds; each event, and the sounds, can be turned off in Settings
- [x] A global hotkey (Ctrl+Alt+Shift+O by default, changeable or off in Settings) shows Ondine from anywhere, and hides it when it's in front
- [x] Settings (General, Connection, VPN protection, Notifications) are saved to `%APPDATA%\Oire\Ondine\settings.json` and survive a missing or damaged file
- [x] The interface is available in English, Russian, Ukrainian, French, Hebrew and German, and a test proves the embedded catalogs load. Changing the language in Settings applies at once, without a restart. Hebrew lays out right to left, and no catalog has fuzzy entries or duplicate menu mnemonics
- [x] Every window passes an automated layout check (no overlapping controls, nothing outside its window, no clipped label), and screenshots of every window in English and Hebrew are written for review
- [x] Help → User manual (F1) opens the HTML manual in the interface language, and Help → About is Shift+F1
- [x] Ondine checks for updates on startup and from Help, shows an accessible "Update available" dialog, and installs a signed update
- [x] The Inno Setup installer registers `.torrent` files and `magnet:` links and creates the Start-menu shortcut toasts need
- [x] all validation commands pass
  - Open until the final review's fixes are validated; the Task 22 run passed all four (1481 tests).

## Validation commands

- translations: `./src/Ondine/locale/scripts/Check-Catalogs.ps1` (fails on fuzzy entries; the build embeds catalogs itself)
- build: `dotnet build Ondine.slnx`
- test: `dotnet test --project tests/Ondine.Tests -- --filter-not-trait "Category=Screenshots"` (the screenshot tests run only on request, see Task 17)
- format check: `dotnet format Ondine.slnx --verify-no-changes`

The commands apply from the task that creates what they need:
- build and format check, from Task 1;
- test, from Task 2;
- translations, from Task 10.

The CI workflow gains each step in the same task.

The build needs GNU gettext's `msgfmt` on `PATH` (`winget install mlocati.GetText`). wxKit only
warns when it is missing, but this project treats MSBuild warnings as errors, so a build without it
fails instead of silently shipping English only.

## Context

### Reference repositories

Paths below are relative to each repository's root. Read them on GitHub, or in a local clone if there is one. Committed files never name local paths or private repositories.

- **PlanCake:** https://github.com/Oire/plan-cake, the most current Oire .NET app, with CI, `global.json`, installer, help, changelogs and NetSparkle updates. Files are copied from it and renamed by hand.
- **SIC!:** https://github.com/Oire/sic, for the clipboard, JSON settings and translation tests.
- **wxKit:** https://github.com/trypsynth/wxkit, NuGet `WxKit` **0.1.1**. The app template is `src/WxKit.Templates/templates/app-csharp/`. The docs to read are `docs/getting-started.md` and `docs/translating.md`, and the public API surface is listed in `tests/WxKit.Tests/PublicApi.txt`. The wxWidgets sources it builds are under `native/wxWidgets/`.
- **MonoTorrent:** https://github.com/alanmcgovern/monotorrent, pinned to NuGet `MonoTorrent` **3.9.0-alpha.unstable.rev0000** (an exact version, targeting net8.0). Read the source at tag `release-v3.9.0-alpha-0000`. Master isn't wrong, but it's unreleased: there's no package for it, so Ondine would have to build MonoTorrent itself, and its API is still moving (the settings became records, DHT moved onto a shared UDP socket). Nothing in it helps the kill switch.

### Patterns to follow (file that shows each)

- **Project file properties:** PlanCake's `src/PlanCake/PlanCake.csproj` for GitVersion, `SatelliteResourceLanguages` and `TreatWarningsAsErrors`; wxKit's `src/WxKit.Templates/templates/app-csharp/WxKitApp.csproj` for what wxKit needs.
- **App constants, logging, exit codes and unhandled-exception handlers:**
  - PlanCake's `src/PlanCake/Utils/Constants/App.cs`, `Logging.cs` and `ExitCode.cs`.
  - PlanCake's `src/PlanCake/Program.cs`, where the Serilog setup and the handlers live.
- **JSON settings with a test-friendly path:** SIC!'s `src/Sic/Utils/ConfigSerializer.cs` and `src/Sic/Models/AppConfig.cs`, for System.Text.Json. Add an `OverrideFilePath` hook the way PlanCake's `src/PlanCake/Utils/Config.cs` does.
- **Ctrl+V with text or files, and no menu item for it:** SIC!'s `src/Sic/MainWindow.cs`, around line 1368 (`Clipboard.ContainsFileDropList`). Ondine's equivalent uses wxKit's `Clipboard.HasFiles`/`GetFiles`/`GetText`.
- **Changing the language while running:** SIC!'s `MainWindow.ApplyLocalization` re-translates the window and rebuilds its menu when Settings changes the language. Ondine does the same by rebuilding its main window (see Task 16).
- **Help keys:** PlanCake's `src/PlanCake/Ui/HostCommands.cs`: F1 opens the manual, Shift+F1 About.
- **Updates:** PlanCake's NetSparkle setup (the `AppcastUrl` and the Ed25519 public key in `Utils/Constants/App.cs`, and the "Updates" section of its `CLAUDE.md`), and `installer/Build-Installer.ps1` with `-Appcast` and `-Deploy`.
- **CI workflow:** PlanCake's `.github/workflows/dotnet.yml`, which pins gettext by SHA-256 and runs format, build and test.
- **Translation tests:** SIC!'s `tests/Sic.Tests/TranslationCatalogTests.cs` and `PoCatalog.cs`, which reject fuzzy entries.
- **Checking that every window is covered:** PlanCake's `tests/PlanCake.Tests/MnemonicTests.cs` and `TextDirectionTests.cs`. Each keeps a hand-written list of forms, and a reflection test fails when a window type is missing from it.
- **Third-party notices:** PlanCake's `THIRD-PARTY-NOTICES.txt` and `ThirdPartyNoticesTests`.
- **wxKit's GUI test harness:**
  - wxKit's `tests/WxKit.Tests/Program.cs`: a custom entry point that starts the xunit.v3 runner inside `Application.Run`.
  - `Gui.cs` (10-second timeout per GUI body) and `xunit.runner.json` in the same folder. (`Msaa.cs` there is wxKit's own; apps use `AccessibilityInfo` from the package.)
  - wxKit's `global.json`, which selects Microsoft.Testing.Platform.
- **The Settings dialog:** wxKit's `samples/Settings/SettingsDialog.cs`, a `Dialog` with a `Notebook` and a `StdDialogButtonSizer`.
- **Installer:**
  - PlanCake's `installer/`: `plancake.iss`, `Build-Installer.ps1`, `CodeDependencies.iss` and `Languages/Custom.<code>.isl`.
  - PlanCake's `InstallerTests`.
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
    - As built: it also fires on Space while a row is selected, so `TorrentListView` takes Enter itself (`RowOpened`) and drops the Space activation; see CLAUDE.md.
- **Dialogs:**
  - **Questions with custom buttons:** use `MessageDialog` with `SetYesNoCancelLabels` or `SetOKCancelLabels`. On Windows, wxWidgets shows such a dialog as a native task dialog, so the custom labels work. What wxKit doesn't offer is the task dialog's other parts (command links, a "Don't ask again" checkbox, expandable details), so Ondine doesn't use them. A dialog whose style includes `Cancel` returns the Cancel id on Escape.
  - The Settings dialog follows the wxKit sample: a `Dialog` with a `Notebook`, and a `StdDialogButtonSizer` with OK, Cancel and Apply. Settings aren't saved on the fly: turning the kill switch on or changing the adapter stops and rebinds the engine, which mustn't happen while the user is still moving through the fields, so changes apply on OK or Apply.
- **Layout:** sizers only (`BoxSizer`, `FlexGridSizer`, `StdDialogButtonSizer`), never pixel positions or fixed sizes. Spacing comes from `FromDip` or `ConvertDialogToPixels`, so it scales with the DPI.
  - **What a layout check can read:** `Window.Children`, `Rect`, `ClientRect`, `BestSize` and `GetTextExtent(text)`.
  - **Screenshots:** a `WindowDC` on the window, `Blit` into a `MemoryDC` holding a `Bitmap`, then `Bitmap.SaveFile(path, BitmapType.Png)`.
    - As built: the tests' `WindowCapture` uses `PrintWindow` instead, which draws a window hidden behind others too.
- **List columns:** `AppendColumn(title, width)` defaults to width -2, wxWidgets' `wxLIST_AUTOSIZE_USEHEADER` (the WinForms -2), which sizes a column to fit its heading; `SetColumnWidth(column, -2)` does the same later.
- **Global hotkey:** `Window.RegisterHotKey`/`UnregisterHotKey` are bound, but the event raised when the key is pressed (`wxEVT_HOTKEY`) isn't. `Window.NativeHandle` exists, but wxKit offers no hook into a window's procedure, so nothing could see `WM_HOTKEY`. So Ondine registers the hotkey itself, on a hidden message-only window of its own (Task 15).
- **About box:** `AboutBox.Show(AboutDialogInfo, parent)`, the native About box.
- **Sound:** wxKit has no sound class. Ondine plays WAV files through `winmm`'s `PlaySound` (P/Invoke, asynchronous, from a file path).
- **Tray:** `TaskBarIcon` with `SetIcon(bitmap, tooltip)` and its `Menu` property.
  - Dispose of it, or the app keeps running.
  - Its window handles only mouse messages, so reaching it by keyboard must be checked by hand.
  - As built (Task 15): Ondine doesn't use `TaskBarIcon`, whose icon ignores `NIN_KEYSELECT` and `WM_CONTEXTMENU` (wxWidgets issue #16195). `Services/NotifyIconService` adds its own icon through `Shell_NotifyIcon` with `NOTIFYICON_VERSION_4`, and the app ends without it; see CLAUDE.md.
- **Notifications:**
  - Toasts: `NotificationMessage`, after calling `NotificationMessage.MswUseToasts(shortcutPath, appId)` once. Toasts need a Start-menu shortcut that carries the AppUserModelID.
  - **What `MswUseToasts` does with the shortcut** (checked in `native/wxWidgets/src/msw/rt/notifmsgrt.cpp`): a relative path is resolved against the user's Start menu folder, not its Programs folder. If the file is missing, wxWidgets **creates** it, pointing at the running exe; if it exists and wxWidgets reads another AppUserModelID in it, or none, `MswUseToasts` fails: it means to rewrite the shortcut, but opened it read-only. It can't read the ID Inno Setup writes (https://github.com/wxWidgets/wxWidgets/issues/27619), so when the installer's shortcut exists, `ToastPresenter.UseToasts` passes the absolute path of a missing file in the data folder instead.
  - The toast template is `ToastText02` with no `<audio>` element, so Windows always plays its default notification sound with a toast. wxKit can't make a toast silent.
- **Announcements:** `LiveRegion` is a control; its instance method `Announce(message, priority)` returns false when no UI Automation client is listening. The priority defaults to High, so every call passes `AnnouncementPriority.Medium` explicitly unless it means High.
- **Culture:** `UILocale` can't be set to a language (it has only `UseDefault()`, `CurrentName` and `PreferredLanguages`), so number and date formats follow .NET's `CultureInfo`, set by Ondine itself.
- **Single instance:** `SingleInstance.Claim(name, args)` returns null when another copy took the arguments. `MessageReceived` delivers them on the GUI thread.
- **Clipboard and drops:**
  - The clipboard: `Clipboard.HasText`/`GetText` and `HasFiles`/`GetFiles`.
  - Dropped files: `Window.DragAcceptFiles(true)` plus the `DropFiles` event.
- **Translations:**
  - The domain defaults to the assembly name (`ondine`), so the project sets `<WxKitTranslationDomain>Ondine</WxKitTranslationDomain>`, and the code uses `App.Name` as the domain everywhere.
  - Import `using static WxKit.Gettext;` and mark strings with `_`, `_n`, `_p` and `_pn`.
    - As built (Task 10): `Engine/` and `KillSwitch/` don't reference wxKit; they mark their strings with `EngineText._` (`using static Oire.Ondine.Engine.EngineText;`).
  - Call `Translations.Use(App.Name, language)` before creating any windows. `Translations.Current.IsLoaded(domain)` reports whether a catalog was found.
    - As built (Task 10): call `Utils/InterfaceLanguage.Apply`, never `Translations.Use` directly: it loads the catalogs from `ondine.dll`, then sets the layout direction and the cultures.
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
  - `FileCreationOptions`: `PreferSparse` (the default) or `PreferPreallocation`, which reserves each file's full size when it's created. In this build it only reaches zero-length files; see Task 4's as-built note on reserving disk space.
  - `ClientEngine.UpdateSettingsAsync` rebinds the listeners and leaves running torrents alone.
- **Factories:** `Factories` is immutable and fixed when the `ClientEngine` is built; each `WithXxx` returns a modified copy. Anything that depends on the current address has to be decided **at call time**, inside the creator, never when the engine is built.
  - **Outgoing peers:** `WithPeerConnectionCreator("ipv4", uri => new SocketPeerConnection(uri, boundConnector))`, and the same for `"ipv6"`, where the connector implements `ISocketConnector`. `WithSocketConnectorCreator` does **not** affect peer connections.
  - **HTTP trackers and web seeds:** `WithHttpClientCreator(family => new HttpClient(handler, disposeHandler: false))`. MonoTorrent disposes the client after every request, so the handler must not go with it.
    - **HTTP trackers need their own creators** (found in Task 3): MonoTorrent's default `"http"` and `"https"` tracker creators call the HTTP client creator of `Factories.Default`, the instance that built them, not the copy `WithHttpClientCreator` returns. So `EngineBuilder` also registers `WithTrackerCreator("http"/"https", uri => new Tracker(new HttpTrackerConnection(uri, creator, family), ...))`; `BindingTests` fails without it. Web seeds do use `WithHttpClientCreator`.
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
  - `Engine/` and `KillSwitch/` never reference wxKit, and never reference `Services/Configuration`.
  - `Engine/` defines its own option records (`EngineOptions`, `SeedingGoal`); `Program` and the Settings dialog map `AppSettings` onto them.
  - `Ui/` never touches MonoTorrent types; it only uses `Engine/`'s own records and methods.
  - This keeps a WinForms fallback a `Ui/`-only rewrite.
- **Target:** `net10.0-windows10.0.19041.0` with `RuntimeIdentifier` `win-x64`, Windows only in v1. The Windows TFM gives the WinRT `Windows.Networking.Connectivity` API that reports metered connections. Native AOT is off; it's unverified for MonoTorrent.
- **Tests:** a single xunit.v3 test project with AwesomeAssertions, using wxKit's GUI-thread entry point. Plain unit tests live there too.
- **Installed only:** v1 has no portable version. The data folder is always `%APPDATA%\Oire\Ondine`, toasts are the only notification path, and start with Windows and the file associations always apply.
- **Settings:** JSON (System.Text.Json with a source-generated context) at `%APPDATA%\Oire\Ondine\settings.json`.
- **Announcements:**
  - Windows toasts for background events, for everyone, each with Ondine's own sound.
  - `LiveRegion` for in-window feedback on the user's own actions.
  - No Prism or Refractor in v1.
- **Sounds:** CC0 sounds from Kenney's "Interface Sounds" and "UI Audio" packs (https://kenney.nl/assets), one per background event, converted from Ogg Vorbis to WAV once with ffmpeg and committed. Each file is credited in `THIRD-PARTY-NOTICES.txt` (original name, pack, address, CC0), though CC0 doesn't require it.
- **Updates:** NetSparkle's core (`NetSparkleUpdater.SparkleUpdater`) without its WinForms interface, behind Ondine's own wxKit dialogs, with an Ed25519-signed appcast at `https://ondine.oire.dev/appcast.xml`, built and deployed by the release script as PlanCake's is.
- **Ondine decides what runs:** MonoTorrent has no queue, so Ondine starts and stops torrents itself. One pure planner (`RunPlanner`, Task 8) takes every torrent's holds (paused by the user, blocked by the VPN, paused on a metered network, stopped for lack of space, or a reached seeding goal) and the limits on active downloads and seeds, and returns which torrents run and which are Queued. Every change (add, pause, resume, finish, a block, a metered change, a settings change) re-runs it, so the reasons can never contradict each other.
- **Statuses:** Fetching details, Checking, Queued, Downloading, Seeding, Paused, Paused (metered network), Blocked by VPN, Error. Ondine Web uses the same words, except the two that only the desktop app has.
- **Port forwarding:** UPnP, NAT-PMP and local peer discovery are always off in v1. Users without a VPN who want incoming connections forward the port in their router by hand and set the same port in Settings; the README and manual explain how.
- **Warnings:** every warning is an error except NuGet security advisories (NU1901–NU1904). They stay visible warnings so an advisory on a dependency of the alpha MonoTorrent pin doesn't block the build.
- **Out of scope for v1:**
  - Search, the SOCKS5 proxy mode, Refractor, streaming.
  - A portable version.
  - Labels or categories of the user's own (the View → Show filter covers the built-in groups).
  - macOS and Linux builds, which would need `SO_BINDTODEVICE`/`IP_BOUND_IF` binding.

## Development approach

- One task at a time; the validation commands that apply so far pass before the next task starts.
- Code changes come with tests for the new and changed behavior, success and error paths, unless the change is UI-only or the user said to skip tests. Interface tasks still add `AccessibilityInfo` checks for the controls they create.
- A test that cannot pass until a later task is still written now, with `Skip = "Until Task N"`, so the validation commands still pass; task N removes the skip.
- **Test seams:** `Ui/` tests never drive the real engine or network. They use the small interfaces the engine side implements: `ITorrentService` (snapshot, add, pause, resume, remove, apply options, and the events), `IKillSwitchState` (state, reason, `StateChanged`), `IMeteredState`, `IAutostart` and `IHotkeyRegistrar`. Each is created in the task that creates its class, and tests use hand-written fakes.
- Keep backward compatibility unless the user asked for a breaking change. Nothing has shipped yet, so this binds from the first release on.
- When scope changes, update this plan: new tasks get a "➕" prefix, blockers a "⚠️" prefix.
- **Task 3 is a go/no-go gate.** If any kind of traffic in it can't be bound to the chosen address without forking MonoTorrent, stop, mark the task "⚠️", and ask the user before going on.
- **Threads:** every `Ui/` handler of an `Engine/` or `KillSwitch/` event marshals onto the GUI thread through `Application.Post` before touching any wxKit object.
- **Tests that need the network or the engine** run on the test runner's thread with their own timeout (a `CancellationToken`), never inside `Gui.Run`. `Gui.Run` gives up after 10 seconds.
- **Interface strings:**
  - Every string the user sees goes through `_()` from the start.
  - Messages announced or shown are short sentences in plain language.
  - Status words match Ondine Web: Fetching details, Checking, Queued, Downloading, Seeding, Paused, Error, plus the desktop's own Paused (metered network) and Blocked by VPN.
  - Sizes and speeds use 1024-based units written KB, MB, GB and KB/s, as Windows Explorer writes them.
- **Labels:**
  - Every input control gets a visible `StaticText` label created immediately before it.
  - The torrent list also gets `SetAccessibleName`, because screen readers don't take a list's name from a preceding label.
- **Confirmations:** every yes-or-no question has a Cancel style, so Escape means No or Cancel.
- **One type per file, strictly:** every class, record, interface and enum has its own file named after it, nested result enums included. The Files lists below name the main types; any further type a task needs gets its own file beside them.
- **Naming:** classes that do work end in `-er`/`-or` (`InputParser`, `SettingsMapper`) or in `Service` (`SettingsService`, `KillSwitchService`); records and enums are plain nouns. This follows .NET's naming guidelines, which ask for nouns and noun phrases. The exceptions are windows and dialogs (named after what they are, `MainWindow`, `ColumnsDialog`), and small static helpers named after their subject (`Formatting`, `TorrentActions`, `RemoveConfirmation`, `ToastShortcut`, `InterfaceLanguage`). No type is named like its namespace (a `Settings` class in a `Settings` folder), which C# can't resolve.
- **Layout without a designer:** sizers only, no pixel coordinates or fixed sizes, consistent spacing from `FromDip`. Labels sit before their fields, the dialog buttons in a `StdDialogButtonSizer`. Task 17 adds an automated layout check and screenshots for every window built before it; from then on, every new window joins both, and the task that adds or changes a window looks at its screenshots (English and Hebrew) before finishing.
- **Public repository:** committed files never name local paths, private repositories or private tools. Refer to public repositories by their GitHub address.

## Implementation steps

### Task 1: Create the repository skeleton and an empty main window

#### Files
- Create: `.editorconfig`, `.gitattributes`, `.gitignore`, `GitVersion.yml`, `global.json`, `Ondine.slnx`, `LICENSE`, `README.md`, `CHANGELOG.md`, `CLAUDE.md`
- Create: `.github/workflows/dotnet.yml`, `.github/dependabot.yml`, `.github/release.yml`
- Create: `src/Ondine/Ondine.csproj`, `src/Ondine/Program.cs`, `src/Ondine/Ui/MainWindow.cs`
- Create: `src/Ondine/Utils/Constants/App.cs`, `src/Ondine/Utils/Constants/ExitCode.cs`, `src/Ondine/Utils/Constants/Logging.cs`

#### Steps
- [x] Copy the UI-neutral files from PlanCake:
  - `.editorconfig`: drop the `[*.Designer.cs]` section and the `[*.{bat,cmd}]` CRLF section; keep 4-space indentation and `end_of_line = lf`.
  - `.gitattributes`: `* text=auto eol=lf` for everything, with no CRLF exception. PlanCake keeps `.bat` and `.cmd` files CRLF because cmd.exe misreads LF batch files, and Ondine has no batch files (Task 19 drops PlanCake's `build-installer.bat` wrapper). Keep the binary entries.
  - `.gitignore`, `GitVersion.yml`, `.github/dependabot.yml`, `.github/release.yml`.
  - `global.json`: PlanCake's SDK pin plus `"test": { "runner": "Microsoft.Testing.Platform" }`.
  - `LICENSE`: Apache 2.0, copyright Oire Software.
- [x] Create `src/Ondine/Ondine.csproj` (`WinExe`, `net10.0-windows10.0.19041.0`, `RuntimeIdentifier` `win-x64`, `RootNamespace` `Oire.Ondine`, `AssemblyName` `ondine`):
  - `Nullable`, `ImplicitUsings`, `TreatWarningsAsErrors`, and `MSBuildTreatWarningsAsErrors` so wxKit's catalog warnings fail the build.
  - `WarningsNotAsErrors` and `MSBuildWarningsNotAsErrors` both `NU1901;NU1902;NU1903;NU1904`, so NuGet security advisories stay warnings. Check it: add a package version with a known advisory to a scratch copy of the project, build, and confirm the build passes with a warning; then remove it.
  - GitVersion.MsBuild with `IncludeSourceRevisionInInformationalVersion=false`.
  - `SatelliteResourceLanguages` `en;ru;uk;fr;he;de`.
  - Packages: `WxKit` pinned to the released NuGet `0.1.1` (master only adds documentation since), `MonoTorrent` pinned to `3.9.0-alpha.unstable.rev0000`, and PlanCake's Serilog packages. Moving either is a deliberate change, never a floating version.
  - `InternalsVisibleTo` `Ondine.Tests`.
  - `PublishAot` false.
- [x] Port the constants from PlanCake:
  - **`App.cs`:**
    - `Name = "Ondine"`, used as the gettext domain, the folder and file names.
    - `AppUserModelId = "Oire.Ondine"`.
    - `ToastShortcutPath = @"Oire\Ondine.lnk"`, relative to a Programs folder of the Start menu.
    - `DataFolder`: `%APPDATA%\Oire\Ondine`, through a pure helper `DataFolderFor(string appData)` that tests can call, and `SettingsFileFor(string appData)` (`<data folder>\settings.json`). There's no portable mode.
    - `AppcastUrl = "https://ondine.oire.dev/appcast.xml"`; the Ed25519 public key comes in Task 20.
  - `ExitCode.cs` and `Logging.cs` (the log file name constants).
- [x] Write `Program.cs` following wxKit's template:
  - The Serilog setup and the unhandled-exception handlers.
  - `Application.UnhandledException` logged and marked `Handled`.
  - `Application.Run` showing an empty `MainWindow` (a `Frame` titled "Ondine").
  - Translations come in Task 10.
- [x] Write `Ondine.slnx` with `/src/`, `/tests/` and solution-item folders.
- [x] Write `.github/workflows/dotnet.yml` from PlanCake's. It runs restore, format check and build only; Task 2 adds the test step, and Task 10 adds the pinned gettext download and the catalog check.
- [x] Write the first documents:
  - `README.md`: what Ondine is, building from source, license.
  - `CHANGELOG.md`: Keep a Changelog, with an Unreleased section.
  - `CLAUDE.md`: adapted from PlanCake's, with the accessibility, localization, threading, layering, one-type-per-file, naming, layout and public-repository rules from this plan's Context and Development approach. It stays under about 40,000 characters: when it grows past that, each area's details move to `docs/architecture/<area>.md`, and `CLAUDE.md` keeps a list of those files with one line each, saying to read an area's file before working on it.
- [x] `dotnet build Ondine.slnx` and the format check succeed, and the window opens and closes cleanly by hand.

### Task 2: Set up the test project with wxKit's GUI-thread harness

#### Files
- Create: `tests/Ondine.Tests/Ondine.Tests.csproj`, `tests/Ondine.Tests/Program.cs`, `tests/Ondine.Tests/Gui.cs`, `tests/Ondine.Tests/xunit.runner.json`
- Create: `tests/Ondine.Tests/AppConstantsTests.cs`, `tests/Ondine.Tests/Ui/MainWindowTests.cs`
- Modify: `Ondine.slnx`, `.github/workflows/dotnet.yml`

#### Steps
- [x] Create `Ondine.Tests.csproj` on xunit.v3:
  - `OutputType` `Exe`, `XunitAutoGeneratedEntryPoint` false, the same target, runtime and warning settings as the app.
  - Packages: AwesomeAssertions, coverlet.collector.
  - A project reference to `src/Ondine`.
- [x] Copy wxKit's `tests/WxKit.Tests/Program.cs` and `Gui.cs` (https://github.com/trypsynth/wxkit), cut down to what an application needs. `Msaa.cs` isn't needed: `AccessibilityInfo` ships in the package.
  - The runner starts inside `Application.Run`.
  - `Gui.Run`/`Gui.WithFrame` run test bodies on the GUI thread.
  - Unhandled exceptions are collected.
- [x] Add `xunit.runner.json` with `parallelizeTestCollections` false.
- [x] tests for `App.DataFolderFor` and `App.SettingsFileFor`: the folder is `<appData>\Oire\Ondine`, and the settings file is inside it.
- [x] GUI test in `Ui/MainWindowTests.cs`: `MainWindow` builds on the GUI thread, its `AccessibilityInfo` name is "Ondine", and disposing it raises no unhandled exception.
- [x] Add the test validation command (with its `--filter-not-trait "Category=Screenshots"`) to the CI workflow; it passes locally and in CI.

### Task 3: Bind every engine socket to one address (go/no-go)

#### Files
- Create: `src/Ondine/Engine/Binding/BindAddress.cs`, `src/Ondine/Engine/Binding/BindMode.cs`, `src/Ondine/Engine/Binding/BindingUnavailableException.cs`
- Create: `src/Ondine/Engine/Binding/BoundSocketConnector.cs`
- Create: `src/Ondine/Engine/Binding/HttpHandlerHolder.cs`
- Create: `src/Ondine/Engine/Binding/BoundUdpTrackerConnection.cs`
- Create: `src/Ondine/Engine/Binding/NullPortForwarder.cs`, `src/Ondine/Engine/Binding/NullLocalPeerDiscovery.cs`
- Create: `src/Ondine/Engine/EngineOptions.cs`, `src/Ondine/Engine/EngineBuilder.cs`
- Create: `THIRD-PARTY-NOTICES.txt`
- Modify: `src/Ondine/Ondine.csproj` (copy `THIRD-PARTY-NOTICES.txt` to the output)
- Create: `tests/Ondine.Tests/Engine/Binding/LoopbackServers.cs`, `tests/Ondine.Tests/Engine/Binding/BindingTests.cs`, `tests/Ondine.Tests/Engine/Binding/EngineBuilderTests.cs`, `tests/Ondine.Tests/ThirdPartyNoticesTests.cs`

#### Steps
- [x] Write `BindAddress`, a thread-safe holder with three modes:
  - **Any:** the kill switch is off.
  - **Bound:** an IPv4 address and an optional IPv6 address. Only a global unicast (2000::/3) or unique-local (fc00::/7) IPv6 address is accepted, never link-local `fe80::`. Unique-local is allowed because some VPNs hand them out (Mullvad's WireGuard uses `fc00:bbbb::`), and the address only ever comes from the adapter the user chose (decided after Task 3; Task 7 changes the code). Temporary IPv6 addresses can't be told apart from an `IPAddress`, so `WindowsNetworkSource` (Task 7) filters them out (`SuffixOrigin.Random`) before they get here.
  - **Blocked.** `BindAddress` is created Blocked when the kill switch is enabled in settings, and Any otherwise, before the engine is built, so there's never a moment of "any address" with the switch on.
  - `For(AddressFamily)` returns the address to bind for that family, `IPAddress.Any`/`IPv6Any` when the mode is Any, and throws `BindingUnavailableException` when blocked or when there's no address for that family.
  - A `Changed` event.
- [x] Write `BoundSocketConnector` (`ISocketConnector`). For each connection it:
  - Reads `BindAddress.For(remote.AddressFamily)` at call time.
  - Creates the socket and binds it to `(address, 0)`.
  - Connects with the caller's cancellation token.
  - Fails closed: an exception from `BindAddress` stops it before any socket is opened.
- [x] Write `HttpHandlerHolder`:
  - It owns the current `SocketsHttpHandler`, whose `ConnectCallback` binds to `BindAddress.For(...)` before connecting. `PooledConnectionLifetime` is 1 minute as a safety net.
  - On every `BindAddress.Changed` (block, rebind, switch on or off), it swaps in a fresh handler and disposes the old one, so no pooled connection outlives a rebind.
  - The HTTP client creator reads `holder.Current` on every call.
- [x] Write `BoundUdpTrackerConnection`: a copy of MonoTorrent's `UdpTrackerConnection` from tag `release-v3.9.0-alpha-0000`, changed to create `new UdpClient(new IPEndPoint(BindAddress.For(family), 0))` per request. Credit MonoTorrent (MIT) in `THIRD-PARTY-NOTICES.txt` and in a header comment.
- [x] Write `EngineOptions` (port, maximum connections, download and upload limits, `EnableDht` (true by default; tests turn it off), and `ReserveDiskSpace`, used from Task 4) and `EngineBuilder`. The builder creates `EngineSettings` and `Factories` from `EngineOptions` and `BindAddress`:
  - `ListenEndPoints` and `DhtEndPoint` on the bound addresses, with no `"ipv6"` entry when there's no IPv6 address.
  - **While Blocked:** no `ListenEndPoints` entries at all and `DhtEndPoint = null`, so nothing listens and DHT sends nothing. The builder never calls `BindAddress.For` in this mode.
  - Peer connection creators for `"ipv4"` and `"ipv6"`, both using `BoundSocketConnector`.
  - `WithHttpClientCreator(family => new HttpClient(holder.Current, disposeHandler: false))` and the UDP tracker creator.
  - `AllowPortForwarding` and `AllowLocalPeerDiscovery` always false, with the null port forwarder and null local peer discovery always registered.
  - `ToListenSettings()` for rebinding later through `UpdateSettingsAsync`.
- [x] Write `LoopbackServers`, test servers that need no admin rights. Each records the source address of what reaches it:
  - A `TcpListener` on 127.0.0.1 that records each accepted connection's `RemoteEndPoint`.
  - A `TcpListener` that answers a minimal `HTTP/1.1 200 OK` response and records the client address. Not `HttpListener`, which needs admin rights.
  - A `UdpClient` on 127.0.0.1 that records each sender.
- [x] Positive tests: with `BindAddress` bound to 127.0.0.2, each path's connection arrives from 127.0.0.2:
  - `BoundSocketConnector`.
  - An `HttpClient` from the engine's factory.
  - `BoundUdpTrackerConnection`.
  - After a rebind to 127.0.0.3, the next HTTP request arrives from 127.0.0.3, which proves the handler swap.
  - Every attempt has a 5-second cancellation timeout.
- [x] Negative tests, against one of the machine's own non-loopback IPv4 addresses, with a server listening on `IPAddress.Any`. If the machine has none, the test is skipped with that reason. Windows may deliver traffic to its own addresses internally, so a socket bound to 127.0.0.1 might still reach the machine's own LAN address. If the control and the bound case both connect, that's local delivery, not a leak, and it must not trigger the go/no-go stop: the test then skips with that reason, and the positive tests (the recorded source address) are the proof.
  - **Control:** an unbound socket reaches the server.
  - **Bound to 127.0.0.1:**
    - TCP and HTTP fail within 2 seconds, with a socket error from a small allowed set (address not available, network or host unreachable).
    - UDP never reaches the server within 2 seconds.
  - **Blocked:** all three connectors throw `BindingUnavailableException` without opening a socket.
- [x] tests for `EngineBuilder` and the notices:
  - There are no IPv6 entries when there's no IPv6 address, and IPv6 connections throw.
  - With a global IPv6 address (a documentation address such as `2001:db8::1`), `For(InterNetworkV6)` returns it and the builder's `"ipv6"` endpoint uses it; a link-local address is refused. No real IPv6 connection is attempted, since most CI machines have no IPv6.
  - While Blocked, the settings have no listen endpoints and no DHT endpoint.
  - Port forwarding and local peer discovery are off with the switch both on and off.
  - `ThirdPartyNoticesTests`, after PlanCake's: every package reference and the copied MonoTorrent file has an entry in `THIRD-PARTY-NOTICES.txt`, and the file is copied to the output.
- [x] If any path can't be bound without forking, stop here: mark this task "⚠️" and ask the user. Otherwise the validation commands pass.

### Task 4: Wrap MonoTorrent in a torrent service with Ondine's own records

#### Files
- Create: `src/Ondine/Engine/TorrentService.cs`, `src/Ondine/Engine/ITorrentService.cs`, `src/Ondine/Engine/TorrentInfo.cs`, `src/Ondine/Engine/TorrentStatus.cs`, `src/Ondine/Engine/AddResult.cs`, `src/Ondine/Engine/AddOutcome.cs`, `src/Ondine/Engine/TorrentFileInfo.cs`, `src/Ondine/Engine/TorrentFileEntry.cs`, `src/Ondine/Engine/StatusMapper.cs`, `src/Ondine/Engine/DiskSpaceChecker.cs`, `src/Ondine/Engine/IFreeSpaceSource.cs`
- Create: `tests/Ondine.Tests/Engine/TorrentServiceTests.cs`, `tests/Ondine.Tests/Engine/StatusMapperTests.cs`, `tests/Ondine.Tests/Engine/DiskSpaceCheckerTests.cs`

#### Steps
- [x] Define the records `Ui/` will see; nothing outside `Engine/` touches MonoTorrent types:
  - `TorrentInfo`: Id (info hash as hex), Name, Status, Progress, Size, DownloadRate, UploadRate, SeedsConnected, SeedsTotal, PeersConnected, PeersTotal, TimeLeft, Ratio, SavePath, ErrorText.
  - `TorrentStatus`: FetchingDetails, Checking, Queued, Downloading, Seeding, Paused, PausedMetered, BlockedByVpn, Error. Queued and PausedMetered are used from Task 8.
  - `AddResult`: an `AddOutcome` (Added, AlreadyPresent, Invalid, NotEnoughSpace) with the Id, or a reason; for NotEnoughSpace, the bytes needed and the bytes free.
  - `TorrentFileInfo`: the torrent's name, info hash, and its files (`TorrentFileEntry`: index, path relative to the torrent's folder, size).
- [x] Write `TorrentService` over a `ClientEngine` created by `EngineBuilder`, implementing `ITorrentService` (everything `Ui/` calls, and the events):
  - Adding:
    - `ReadTorrentFileAsync(path)` returns a `TorrentFileInfo` without adding anything. A file that can't be read gives a `TorrentFileInfo` whose `Reason` says why (`IsValid` false).
    - `AddMagnetAsync(string uri, string folder)`.
    - `AddTorrentFileAsync(string path, string folder, IReadOnlySet<int>? skippedFiles = null)` gives skipped files `Priority.DoNotDownload`.
    - Duplicates are detected by info hash.
  - `PauseAsync`, `ResumeAsync`, `RemoveAsync(id, deleteFiles)`, `PauseAllAsync`, `ResumeAllAsync`. `RemoveAsync` also deletes the stored `.torrent` copy and the torrent's cache entries (Task 5).
  - `ApplyOptionsAsync(EngineOptions)`: the only way settings reach the engine. It rebuilds the engine settings through `EngineBuilder` with the **current** `BindAddress` (so a port change while protected keeps the bound address, and while Blocked there's still no listener or DHT), applies them with `UpdateSettingsAsync`, and updates `DiskSpaceChecker`'s on/off flag. It shares one lock with `RebindAsync` (Task 7), so a settings change and a kill-switch rebind never interleave.
  - `GetSnapshot()` returns the list in the order torrents were added.
  - Events, all raised on the thread they happen on:
    - `TorrentAdded`.
    - `TorrentFinished`, only when `OldState == Downloading` and `NewState == Seeding`, so a restored complete torrent going Hashing → Seeding at startup stays silent.
    - `TorrentFailed`.
  - **Interface strings in `Engine/`** (found in Task 4): `Engine/` can't reference wxKit, so its few user-facing strings (add refusals, error texts, the sizes in them) go through `EngineText._`, which `Program` points at wxKit's `Gettext._` at startup (`EngineText.UseTranslator`). wxKit's extractor finds calls named `_`, so these strings reach the catalogs too. `EngineText.Size` writes 1024-based sizes; `Ui/Formatting` (Task 11) can reuse it.
  - The free space comes from `DriveFreeSpaceSource` (`DriveInfo.AvailableFreeSpace`); a drive Windows doesn't report on lets the torrent in. A shortage is a `DiskSpaceShortage` (bytes needed, bytes free, drive) whose `Describe()` is the error text.
- [x] Write `StatusMapper`, following the status mapping in Technical details. ETA = remaining bytes divided by the download rate, unknown when the rate is 0. The ratio uses the cumulative byte counts Task 5 adds; until then, this session's.
- [x] Handle errors per torrent:
  - A write failure (disk full, missing folder) stops only that torrent, with the reason in `ErrorText`.
  - An invalid magnet link or a broken `.torrent` returns `AddResult` with `Invalid` and a reason, never an exception. `ReadTorrentFileAsync` reports a broken file the same way.
- [x] Reserve disk space, when `EngineOptions.ReserveDiskSpace` is on (the setting "Reserve disk space when adding", on by default):
  - `EngineBuilder` sets `FileCreationOptions.PreferPreallocation`, so files take their full size on disk as soon as they're created; off, `PreferSparse`.
  - As built: `FileCreationOptions` only reaches zero-length files in this MonoTorrent build, because `DiskWriter` makes every data file sparse, so Ondine leaves it at its default and preallocates itself. `FileCreatingPieceWriter`, which wraps `DiskWriter` and creates each file once before the first write to it, reads `EngineBuilder.PreallocateFiles` as it creates each file. On, it makes a normal file and sets its length to the full size, which allocates all of it; `DiskWriter` then finds the file and opens it as it is. A file that doesn't fit fails the write with the file system's error and is deleted. Off, `DiskWriter.CreateAsync` makes it sparse. `Build` sets the flag from `ReserveDiskSpace` and `ApplyOptionsAsync` changes it, so a change applies to the next file created. A file already on disk (a resumed download) is left as it is.
  - `DiskSpaceChecker` compares the bytes still to download (the files not skipped, minus what's already on disk) with the free space of the target folder's drive, read through `IFreeSpaceSource` (`DriveInfo.AvailableFreeSpace` in the app, a fake in tests).
  - A `.torrent` that doesn't fit is refused: `AddResult` with `NotEnoughSpace`, the bytes needed and the bytes free, and nothing is added.
  - A magnet link is checked when its metadata arrives (Metadata → any other state). If it doesn't fit, the torrent is stopped with the error "Not enough disk space: needs 18 GB, 7 GB free on D:", which raises `TorrentFailed`. MonoTorrent can't be put into its own Error state from outside, so this is Ondine's own `noSpace` hold with its error text, persisted in Task 5, so a restart doesn't start it again.
  - Every torrent whose metadata is known is also checked when it starts and when it's resumed, so one restored from the cache can't fill the disk; resuming one held for space checks again and is refused with the same message if it still doesn't fit.
  - Torrents added together are checked against the free space left after the ones before them.
- [x] tests for `StatusMapper`:
  - Walk `Enum.GetValues<TorrentState>()` and assert every value is mapped, so a state added by a MonoTorrent update fails the test.
  - ETA and ratio with a zero rate, a finished torrent, and a zero size.
- [x] tests for `TorrentService`:
  - Duplicate detection.
  - `ReadTorrentFileAsync` lists the files, and skipped files get `DoNotDownload`.
  - `TorrentFinished` fires on Downloading → Seeding, but not on Hashing → Seeding.
  - Invalid magnet links, broken files and a missing folder.
- [x] tests for `DiskSpaceChecker` and the space rules: a torrent that fits, one that doesn't, skipped files left out of the count, two torrents that fit alone but not together, a magnet link stopped when its metadata shows it doesn't fit, the check on resume, and nothing checked with the setting off. `EngineBuilder` sets `PreferPreallocation` only with the setting on.
  - As built: `EngineBuilder.Build` sets `PreallocateFiles` only with the setting on; `FileCreatingPieceWriterTests` show a new file fully allocated with it on, sparse with it off, the choice read as each file is created, a file already there left alone, and a file that doesn't fit failing the write. `TorrentServiceTests` show `ApplyOptionsAsync` deciding how the next file is created, and the loopback download checks its files aren't sparse.
- [x] tests for `ApplyOptionsAsync`: a port change while bound keeps the bound address in the listen endpoints; while Blocked there are still none; the reserve-disk-space flag reaches `DiskSpaceChecker`.

### Task 5: Persist torrents, keep totals, enforce the seeding goal, and prove a real download

#### Files
- Create: `src/Ondine/Engine/TorrentStorageService.cs`
- Create: `src/Ondine/Engine/SeedingGoal.cs`, `src/Ondine/Engine/SeedingGoalKind.cs`
- Modify: `src/Ondine/Engine/TorrentService.cs`
- Create: `tests/Ondine.Tests/Engine/TorrentStorageServiceTests.cs`, `tests/Ondine.Tests/Engine/SeedingGoalTests.cs`, `tests/Ondine.Tests/Engine/LoopbackDownloadTests.cs`

#### Steps
- [x] Write `TorrentStorageService`, saved in the data folder:
  - The torrent list, `torrents.json`. Shape in Technical details: Id, source (magnet link or stored `.torrent` copy), save folder, skipped files, the holds (`userPaused`, `pausedByBlock`, `pausedByMetered`, and `noSpaceError`, the text of a lack-of-space stop, or null), added date, cumulative uploaded and downloaded bytes, seeding seconds.
  - MonoTorrent's cache folder (`cache\`) for metadata and fast-resume data.
  - Removing a torrent deletes its `torrents\<id>.torrent` copy and its cache entries, whether or not its downloaded files are deleted.
  - Write through a temporary file. A damaged list is logged, kept as `torrents.json.bak`, and replaced by an empty one.
- [x] Keep the totals across restarts:
  - Add this session's `DataBytesSent`/`DataBytesReceived` and the seconds spent seeding to the stored totals on every save and on exit.
  - Compute the ratio and the seeding-time goal from the totals.
  - Save on every add, remove, pause or resume, every 5 minutes, and on exit.
  - **Found in Task 5:** MonoTorrent sets a torrent's `DataBytesSent`/`DataBytesReceived` back to zero whenever it stops (`StoppingMode`, `ErrorMode`). So `TransferTotals` folds in what the counters grew by since the last fold, treats lower counters as a reset, and `TorrentService` folds before every stop it makes and on every state change.
  - `TorrentService.RestoreAsync()` adds the stored torrents in order with their holds and totals and starts those nothing holds (after the space check). Task 7 moves the starting into `StartAsync`.
- [x] Write `SeedingGoal`, an `Engine/` record with its `SeedingGoalKind` enum: stop at a ratio, after a seeding time, or never. Never is the default: a finished torrent seeds for as long as Ondine runs, until the user pauses or removes it. `TorrentService.SetSeedingGoal(goal)` applies it, and the service checks once a minute. A torrent that reaches its goal stops seeding: its status becomes Paused, `userPaused` is set so it stays stopped after a restart, and the user can resume it to seed again.
  - **Resuming past the goal** (decided in Task 5): resuming a torrent that has reached its goal sets `resumedPastGoal`, kept in `torrents.json`, so the next check a minute later doesn't stop it again, in this session or the next. Without it, "resume to seed again" would last at most a minute.
- [x] tests for `TorrentStorageService`:
  - A round trip, including every hold and the totals; a `noSpaceError` survives it, so the torrent doesn't start after a restart.
  - Removing a torrent deletes its `.torrent` copy and cache entries.
  - A damaged file.
  - A missing `.torrent` copy: that entry is skipped and logged.
  - Totals keep growing across two simulated sessions.
- [x] tests for `SeedingGoal`: each kind, and the boundaries, measured on the cumulative totals. A torrent reaching its goal is stopped, shows Paused and has `userPaused` set; resuming it seeds again.
- [x] Integration test, after MonoTorrent's `IntegrationTests_RealPieceWriter.cs`. It runs on the runner's thread with a 60-second timeout, not inside `Gui.Run`:
  - `TorrentCreator` makes a small torrent.
  - `TrackerServer` runs on `TrackerListenerFactory.CreateUdp(IPAddress.Loopback, port)`.
  - Two `TorrentService` instances bound to 127.0.0.1, each with `EngineOptions.EnableDht` false and its own temp folder. One seeds and the other downloads to completion.
  - `TorrentFinished` fires once, and the files match.

### Task 6: Settings service with JSON storage

#### Files
- Create: `src/Ondine/Services/Configuration/AppSettings.cs`, `GeneralSettings.cs`, `ConnectionSettings.cs`, `SeedingGoalSettings.cs`, `VpnSettings.cs`, `NotificationSettings.cs`, `ViewSettings.cs` (one record per file, in that folder)
- Create: `src/Ondine/Services/SettingsService.cs`, `src/Ondine/Services/SettingsJsonContext.cs`, `src/Ondine/Services/SettingsMapper.cs`, `src/Ondine/Services/SettingsChangedEventArgs.cs`
- Create: `src/Ondine/Utils/KnownFolders.cs` (the Downloads folder)
- Create: `src/Ondine/Ui/ColumnId.cs`, `src/Ondine/Ui/SortDirection.cs`, `src/Ondine/Ui/ListFilter.cs` (done in Task 6: `ViewSettings` keeps them typed, so the enums exist before Task 11, which gives them their behavior)
- Modify: `src/Ondine/Program.cs`
- Create: `tests/Ondine.Tests/Services/SettingsServiceTests.cs`, `tests/Ondine.Tests/Services/SettingsMapperTests.cs`, `tests/Ondine.Tests/Services/FolderWriteDenial.cs`

#### Steps
- [x] Define the `AppSettings` records with defaults (shape in Technical details):
  - `General`: interface language "System", start with Windows off, close to tray off, download folder = the user's Downloads folder (`SHGetKnownFolderPath(FOLDERID_Downloads)`, falling back to `%USERPROFILE%\Downloads`), ask before adding off, reserve disk space when adding on, show/hide hotkey "Ctrl+Alt+Shift+O" (empty = none), check for updates on startup on.
  - `Connection`: port 0 (random), maximum connections 200, speed limits 0 (unlimited), maximum active downloads 0 and maximum active seeds 0 (no limit), pause on metered networks on, seeding goal Never (with a ratio of 2.0 and 24 hours kept for when the user picks those).
  - `Vpn`: off, no adapter, automatic resume off, first-run prompt not shown yet.
  - `Notifications`: every event on, toasts on, sounds on.
  - `View`: every column visible in the default order, sorted by added order (`sortBy` null), ascending, and the Show filter All.
  - **Found in Task 6:** the records' properties are `{ get; set; }`, not `init`. System.Text.Json's source generator sets every `init` property when it creates a record, so a property missing from the file got `false` or null instead of its default. Changes are still made with `with` and handed to `SettingsService.Update`.
- [x] Write `SettingsService`:
  - `Load()`: a missing file gives the defaults and writes them. A damaged file is logged, kept as `settings.json.bak`, and replaced by the defaults.
  - `Save()` writes through a temporary file and returns whether it succeeded.
  - `Changed` event.
  - `OverrideFilePath` for tests.
  - As built: `Current` holds the settings in force, `Update(settings)` puts new ones in force, saves them and raises `Changed` with the previous and the new settings (`SettingsChangedEventArgs`). A null section, a number out of range or an enum value no member has is put back to its default and logged; a file that exists but can't be read is never overwritten in that session. The file is written with a relaxed encoder, so it reads `"Ctrl+Alt+Shift+O"` and non-ASCII folder names as they are.
- [x] Use a source-generated `JsonSerializerContext` with `JsonSourceGenerationOptions` for camelCase names, indented output and enums as strings (`UseStringEnumConverter`), so the file reads `"kind": "Never"`. Unknown properties are ignored and missing ones take defaults, so later versions can add settings.
- [x] Write `SettingsMapper`: `Connection` and the reserve-disk-space flag → `EngineOptions`, `Connection` → `SeedingGoal` and the run limits (Task 8). `Program` loads settings and passes the mapped records to `EngineBuilder` and `TorrentService`.
  - As built: `ToEngineOptions` and `ToSeedingGoal`; the run limits are mapped in Task 8, which creates `RunLimits`. `Program` builds the engine from the settings (blocked when the kill switch is on), restores the stored torrents, applies the seeding goal, and on exit stops and saves them.
- [x] tests for `SettingsService`: round trip, missing file, damaged file, missing properties, unknown properties, enums written as names, and `Save()` returning false when the folder can't be written (a read-only temp folder).
- [x] tests for `SettingsMapper`: each seeding-goal kind and unlimited speeds.

### Task 7: The kill switch

#### Files
- Create: `src/Ondine/KillSwitch/AdapterInfo.cs`, `src/Ondine/KillSwitch/INetworkSource.cs`, `src/Ondine/KillSwitch/WindowsNetworkSource.cs`
- Create: `src/Ondine/KillSwitch/AdapterMatcher.cs`, `src/Ondine/KillSwitch/KillSwitchService.cs`, `src/Ondine/KillSwitch/IKillSwitchState.cs`, `src/Ondine/KillSwitch/KillSwitchState.cs`, `src/Ondine/KillSwitch/KillSwitchOptions.cs`
- Create: `src/Ondine/Engine/IEngineControl.cs`, `src/Ondine/Engine/ResumeResult.cs`
- Modify: `src/Ondine/Engine/TorrentService.cs`, `src/Ondine/Engine/TorrentStorageService.cs`, `src/Ondine/Program.cs`
- Create: `tests/Ondine.Tests/KillSwitch/KillSwitchServiceTests.cs`, `tests/Ondine.Tests/KillSwitch/AdapterMatcherTests.cs`, `tests/Ondine.Tests/KillSwitch/FakeNetworkSource.cs`, `tests/Ondine.Tests/Engine/BlockSetTests.cs`
- As built: also `tests/Ondine.Tests/KillSwitch/RecordingEngineControl.cs` and `WindowsNetworkSourceTests.cs`; `src/Ondine/Engine/StatusMapper.cs`, `ITorrentService.cs`, `Binding/BindAddress.cs` and `Services/SettingsMapper.cs` changed too. `TorrentStorageService` needed no change: `pausedByBlock` was already kept.

#### Steps
- [x] Write the adapter side:
  - `AdapterInfo`: Name, Id, Description, Kind, IsUp, IPv4, and IPv6, which holds only a global unicast or unique-local address.
  - `INetworkSource`: `GetAdapters()` and a `Changed` event.
  - `WindowsNetworkSource`, built on `NetworkInterface.GetAllNetworkInterfaces()`, `NetworkChange.NetworkAddressChanged` and `NetworkAvailabilityChanged`. Loopback and adapters that are down are listed but marked. Of an adapter's IPv6 addresses it keeps only a global unicast or unique-local one that isn't temporary (`SuffixOrigin.Random` addresses are skipped), preferring global unicast when it has both.
  - As built: an IPv4 link-local address (169.254.0.0/16, what Windows gives an adapter nobody handed an address) doesn't count, so such an adapter blocks instead of looking protected. `AdapterInfo.IsLoopback` marks loopback.
  - As built after the manual review: .NET's `GetAllNetworkInterfaces` asks Windows for every interface, hidden ones included, so it also listed each filter driver bound to each adapter ("Wi-Fi-QoS Packet Scheduler-0000", "Ethernet-WFP Native MAC Layer LightWeight Filter-0000"): 31 of the 52 entries on a Windows 11 laptop with Hyper-V and WSL. `WindowsNetworkSource` now leaves out the interfaces Windows' own table (`GetIfTable2`, read by `KillSwitch/InterfaceTable`) marks with `FilterInterface`; when the table can't be read it logs and leaves them in. `WindowsNetworkSourceTests` checks the table is read at the right offsets (every alias matches .NET's name for the same GUID) and that no filter entry is returned.
- [x] ➕ Accept unique-local IPv6 (fc00::/7) as well as global unicast (2000::/3), as Task 3's `BindAddress` now describes: change `BindAddress`'s IPv6 check (still refusing link-local `fe80::`, multicast and the unspecified address) and its tests, so a unique-local address is accepted and the builder's `"ipv6"` endpoint uses it.
- [x] Write `AdapterMatcher`: the stored Id first, then an exact name match, but only for a PPP adapter (or when no Id was stored). The built-in Windows VPN's PPP adapters can get a new Id on each connection; the name stays the same. Any other adapter with the name under a new Id is a different one (Windows hands names like "Ethernet 3" to the next new adapter), so it gives no match and the kill switch blocks.
- [x] Write `IEngineControl`, implemented by `TorrentService`:
  - `StartAsync()`: the first start. Every restored torrent the user didn't pause starts, including those paused by an earlier block, and the block set is cleared.
  - `StopForBlockAsync()`: first applies listen settings with no listener and no DHT (`UpdateSettingsAsync`, as `EngineBuilder` builds them while Blocked), then stops every running torrent and adds it to the block set (persisted as `pausedByBlock`, not `userPaused`), so its status reads Blocked by VPN.
  - `RebindAsync(IPAddress? v4, IPAddress? v6)`, under the same lock as `ApplyOptionsAsync`.
  - `ResumeAfterBlockAsync()`: starts only the torrents in the block set, then clears it.
  - As built: `RestoreAsync` only registers the stored torrents with their holds; `StartAsync` starts them, after the disk-space check, and those held for lack of space stay stopped. `StopForBlockAsync` sets `BindAddress` to Blocked itself, as its very first step, before it waits for the service lock; a torrent that fails to stop is logged and the rest are still stopped, through the same stop that tolerates MonoTorrent's fast-resume write race. `RebindAsync` sets `BindAddress` (Any for two nulls) and applies the listen settings under the lock; when anything in it fails, `BindAddress` goes back to Blocked with no listener and no DHT, and the exception goes on to the kill switch. `TorrentService` knows the switch is blocking from `BindAddress.Mode == Blocked`, which is true exactly while the switch blocks.
- [x] Adding while Blocked or before the first `StartAsync`: the torrent is added to the engine but not started, and goes straight into the block set, so it shows Blocked by VPN and starts with the others.
- [x] Give `TorrentService` the user's side of a block:
  - `ResumeAsync` while the kill switch is Blocked does nothing and returns `ResumeResult.BlockedByVpn`.
  - While Protected, resuming a block-paused torrent by hand removes it from the block set.
  - Pausing a block-paused torrent by hand turns it into a user pause.
  - As built: `ResumeResult` is a plain enum (Resumed, BlockedByVpn, NotEnoughSpace, NotFound), returned by `ResumeAsync` and `ResumeAllAsync`. `StatusMapper.Map` takes a "paused by block" flag, so a stopped torrent in the block set shows Blocked by VPN (the lack-of-space error still comes first).
- [x] Write `KillSwitchService`, implementing `IKillSwitchState`, following the flow in Technical details:
  - **States:** Off, Protected and Blocked, plus a reason. With the switch enabled in settings it starts Blocked, matching `BindAddress` (Task 3), until the first check finds the adapter.
  - **Inputs:** `KillSwitchOptions` (enabled, adapter name and Id, automatic resume), mapped from `AppSettings.Vpn` in `Program`.
  - **When it checks:** `Evaluate()` runs on every `Changed` event, on a 2-second timer, and on `Configure(options)`, serialized so two checks never overlap.
  - **Startup:** `StartAsync` runs once, when the first check reaches Off or Protected, never while Blocked.
  - **Turning the switch on while running** (Off → on): block, `StopForBlockAsync`, bind, `RebindAsync`, then `ResumeAfterBlockAsync`, whatever the auto-resume setting, because the user asked for this change.
  - **Turning it off:** `BindAddress` back to Any, `RebindAsync`, and the block set is resumed.
  - **"Changed"** means either the IPv4 or the IPv6 address changed.
  - Raises `StateChanged`.
  - As built: `StartWatchingAsync()` subscribes to `Changed`, starts the timer and runs the first check; `ConfigureAsync(options)` and `EvaluateAsync()` are awaitable. `Program` restores the torrents, then starts watching, and on exit disposes the kill switch before the torrents. `SettingsMapper.ToKillSwitchOptions` maps `AppSettings.Vpn`. The reasons are plain words through `EngineText._`: "<adapter> is not connected", "No VPN adapter is chosen", "Can't use <adapter>: <message>".
- [x] tests for `KillSwitchService`, with `FakeNetworkSource` and a recording `IEngineControl`:
  - With the switch off, the engine starts at once with "any" address.
  - With the switch on, the engine never starts without the adapter, and the first start resumes every torrent the user didn't pause, even with automatic resume off.
  - The stop happens before anything else when an address disappears or changes, for IPv4 and IPv6 alike.
  - A later block resumes only with automatic resume on, and only the torrents it paused.
  - Turning the switch on while running goes through stop, bind, resume.
  - Turning it off while Blocked resumes the block set.
  - Overlapping events cause a single stop.
  - A binding failure leaves the state Blocked, with the reason.
  - With the switch enabled and the adapter missing at startup, the engine is built with no listener and no DHT, and a magnet link added then isn't started and shows Blocked by VPN.
  - `StopForBlockAsync` removes the listener and DHT before stopping torrents.
  - As built: also a block that sends no "stopped" announce to a UDP tracker on 127.0.0.1 while a user pause does, and a stop for a block that still stops a torrent whose fast-resume file is busy. The real-engine tests live in `KillSwitchServiceTests` and `BlockSetTests`; `WindowsNetworkSourceTests` covers the address choice and the loopback adapter.
- [x] tests for the block set (`BlockSetTests`) and `AdapterMatcher`:
  - Resume is refused while Blocked.
  - A manual resume while Protected removes the torrent from the block set.
  - The block set survives a save and reload as `pausedByBlock`.
  - `AdapterMatcher`: Id first, name match without an Id, the PPP case with a new Id, a non-PPP adapter that took the name under a new Id (no match), no match.

### Task 8: Active-torrent limits and metered networks

#### Files
- Create: `src/Ondine/Engine/RunPlanner.cs`, `src/Ondine/Engine/RunLimits.cs`, `src/Ondine/Engine/TorrentHolds.cs`, `src/Ondine/Engine/RunPlan.cs`
- Create: `src/Ondine/Services/MeteredNetworkService.cs`, `src/Ondine/Services/IMeteredState.cs`, `src/Ondine/Services/IConnectionCostSource.cs`, `src/Ondine/Services/WindowsConnectionCostSource.cs`, `src/Ondine/Services/ConnectionCost.cs`
- Modify: `src/Ondine/Engine/TorrentService.cs`, `src/Ondine/Engine/TorrentStorageService.cs`, `src/Ondine/Engine/StatusMapper.cs`, `src/Ondine/Services/SettingsMapper.cs`, `src/Ondine/Program.cs`
- Create: `tests/Ondine.Tests/Engine/RunPlannerTests.cs`, `tests/Ondine.Tests/Services/MeteredNetworkServiceTests.cs`, `tests/Ondine.Tests/Services/FakeConnectionCostSource.cs`
- As built: also `src/Ondine/Engine/RunCandidate.cs` (the planner's input), `RunDecision.cs` (Run, Queued, Held) and `IMeteredControl.cs` (what `MeteredNetworkService` asks of `TorrentService`); `TorrentEntry.cs`, `ITorrentService.cs` changed too, and `TorrentStorageService` needed no change. Tests: also `tests/Ondine.Tests/Engine/TorrentQueueTests.cs` (the limits on a real engine), `tests/Ondine.Tests/Services/RecordingMeteredControl.cs` and `WindowsConnectionCostSourceTests.cs`.

#### Steps
- [x] Write `TorrentHolds` (a `[Flags]` enum: `User`, `Vpn`, `Metered`, `NoSpace`) and `RunLimits` (maximum active downloads and seeds, 0 = no limit). `TorrentService` keeps each torrent's holds, mapped to and from the persisted flags of Task 5; the block set of Task 7 is the `Vpn` hold, and a reached seeding goal sets `User`.
  - As built: `TorrentEntry.Holds` keeps the flags; `NoSpace` comes and goes with the lack-of-space text. A torrent MonoTorrent stopped with an error has no hold but is held all the same (`RunCandidate.HasFailed`), until the user resumes it.
  - As built: a block gives the `Vpn` hold, and a metered network the `Metered` hold, to every torrent that would run sooner or later (running, queued, or held by the other one), not only the running ones. Otherwise a queued torrent would start in a slot the hold freed, on the metered network or after a block the user didn't resume. A user's pause replaces both holds.
- [x] Write `RunPlanner.Plan(torrents, limits)`, pure logic. Each input has an Id, its holds, whether it's complete, and its added order. The result (`RunPlan`) says, for every torrent, Run, Queued or Held:
  - A torrent with any hold is Held, and never counts against a limit.
  - The others are split into downloads (incomplete) and seeds (complete). Each group runs in added order up to its limit; the rest are Queued.
  - A torrent the user resumed by hand moves to the front of its group's order, so "Resume" on a queued torrent starts it, and the last-started one of that group is queued instead.
  - As built: the most recent hand resume comes first. That order lasts for the session (it isn't in `torrents.json`); pausing a torrent drops it, and Resume all moves no torrent ahead of the others.
- [x] `TorrentService` runs the planner after every change (add, remove, pause, resume, a torrent finishing, a hold set or cleared, a limit changed) and starts or stops torrents to match. Queued torrents show the status Queued; the `TorrentState` mapping is unchanged for torrents that run.
  - As built: the plan is applied under the service lock, stops first, then starts, each start after its space check (one that doesn't fit gets the `NoSpace` hold and the plan is made again). Nothing starts before `StartAsync` or while `BindAddress` is Blocked, checked again before each start; stopping is always allowed. The plan is also made again on every change of a torrent to Seeding, Downloading, Stopped or Error, which covers a finished download, a check that finds a torrent complete, and a torrent that fails. A complete torrent added counts as a download until its check finds it complete.
  - **Found in Task 8 (MonoTorrent):** `StartingMode.WaitForStartingToComplete` sets the next mode (Downloading or Seeding) after awaiting its fast-resume write without looking whether a stop came in meanwhile. A stop in that window is undone: the torrent runs on, and `StopAsync` throws `ObjectDisposedException` from the disposed `StoppingMode`'s token. `StopLockedAsync` stops it again (up to three tries), and should a stale start undo a stop that did finish, the state change makes the plan again, which stops a torrent that has a hold or no slot. `DisposeAsync` tolerates the exception too.
- [x] Write `MeteredNetworkService`, implementing `IMeteredState` (`IsMetered`, `Changed`), over `IConnectionCostSource`:
  - `WindowsConnectionCostSource` uses `Windows.Networking.Connectivity.NetworkInformation`: the connected profiles with internet access, skipping VPN profiles (their cost says nothing about the link underneath). A profile is metered when its `NetworkCostType` is Fixed or Variable, or it's roaming, or over its data limit. `NetworkStatusChanged` raises `Changed`.
  - When `IsMetered` turns true and "Pause on metered networks" is on, every running torrent gets the `Metered` hold (persisted as `pausedByMetered`), shows "Paused (metered network)", and a notification says "Paused: metered network". When it turns false, the `Metered` hold is cleared everywhere and the planner restarts them.
  - Resuming a torrent by hand while metered clears its `Metered` hold, so the user can override; it isn't paused again until the network changes.
  - Turning the setting off clears every `Metered` hold.
  - The kill switch's `Vpn` hold and the `Metered` hold are independent: a torrent runs only when it has neither.
  - As built: `IConnectionCostSource.GetConnections()` lists every connected profile as a `ConnectionCost` (name, `IsVpn`, `HasInternetAccess`, the WinRT `NetworkCostType`, roaming, over the data limit), and `MeteredNetworkService.IsMeteredNetwork` skips VPN profiles and those without internet access, so the rule is tested with the fake. The connection is metered when any profile that counts is. Windows doesn't mark a VPN's profile, so `WindowsConnectionCostSource.IsVpnAdapter` goes by the adapter: PPP, tunnel and virtual (Wintun) interface types, or a description naming a VPN, TAP, TUN, Wintun, WireGuard or AmneziaWG.
  - As built: the holds are set or cleared when `IsMetered` changes, not on every check while it stays metered, so a hand resume lasts until the network turns unmetered and metered again. The first check holds or releases in any case, so the last session's `pausedByMetered` doesn't linger. A torrent added while metered gets the `Metered` hold. `TorrentService` implements `IMeteredControl` (`HoldForMeteredAsync`, `ReleaseMeteredAsync`); `MeteredNetworkService.StartAsync()` subscribes and makes the first check, `ConfigureAsync(pauseOnMetered)` applies the setting. The "Paused: metered network" notification comes from `IMeteredState.Changed` in Task 15.
- [x] `SettingsMapper` maps the limits and the metered setting; `TorrentService.SetRunLimits(RunLimits)` applies a change at once.
  - As built: `ToRunLimits(ConnectionSettings)` (a negative limit is no limit) and `ToPauseOnMetered(ConnectionSettings)`. The method is `SetRunLimitsAsync(RunLimits)`, on `ITorrentService` too, since it starts and stops torrents. `Program` sets the limits, restores the torrents, makes the first metered check, and only then starts the kill switch, so nothing starts on a metered network only to pause; on exit it disposes the kill switch, then the metered watch, then the torrents.
- [x] tests for `RunPlanner`: no limits, a download limit, a seed limit, holds not counting, a hand-resumed torrent jumping the queue, a finished download moving to the seed group, and a removed torrent freeing a slot.
- [x] tests for `MeteredNetworkService`, with `FakeConnectionCostSource`: metered pauses and unmetered resumes, the hand override, the setting off, a VPN profile ignored, and the `Vpn` and `Metered` holds together (VPN back while still metered keeps it paused).
- [x] tests for `StatusMapper`: Queued and PausedMetered.

### Task 9: Command line, single instance, and starting with Windows

#### Files
- Create: `src/Ondine/Services/AddRequest.cs`, `src/Ondine/Services/InputParser.cs`, `src/Ondine/Services/SingleInstanceService.cs`, `src/Ondine/Services/AutostartService.cs`, `src/Ondine/Services/IAutostart.cs`
- Modify: `src/Ondine/Program.cs`
- Create: `tests/Ondine.Tests/Services/InputParserTests.cs`, `tests/Ondine.Tests/Services/AutostartServiceTests.cs`, `tests/Ondine.Tests/Services/SingleInstanceServiceTests.cs`
- As built: also `src/Ondine/Services/AddRequestKind.cs` (Magnet, TorrentFile), `ParsedInput.cs` (the requests, the ignored count and `StartMinimized`) and `ArgumentsReceivedEventArgs.cs`; `src/Ondine/Ui/MainWindow.cs` gained `BringToFront()` (restore, show, raise), tested in `MainWindowTests`.

#### Steps
- [x] Write `InputParser`, which turns text or a list of paths into add requests:
  - Input: command-line arguments, clipboard text, a clipboard file list, or dropped files.
  - Output: `AddRequest`s (magnet link or `.torrent` path) plus a count of ignored items.
  - Accepts `magnet:?xt=urn:btih:` and `urn:btmh:` links, several links separated by line breaks, and `.torrent` files by extension. Anything else is ignored.
  - Ondine's own switches (`--minimized`) are taken out first and never counted as ignored items.
  - As built: `ParseArguments(args, baseFolder)` (magnet links and `.torrent` files, relative paths made full), `ParseText(text)` (magnet links only, one per line; each other non-blank line counts as ignored), `ParsePaths(paths)` (`.torrent` files only) and `IsMagnetLink` (an `xt` or `xt.N` parameter with `urn:btih:` or `urn:btmh:` and a value, percent-encoding allowed). Surrounding spaces and quotes are trimmed. Files aren't checked for existence and duplicates aren't removed; `TorrentService` reports both when they're added.
- [x] Write `SingleInstanceService`, around wxKit's `SingleInstance.Claim(App.AppUserModelId, args)`:
  - The second copy forwards its arguments and exits with `ExitCode.Success`.
  - The first copy parses forwarded arguments and raises an `ArgumentsReceived` event with the `AddRequest`s; Task 12 wires it to the add flow.
  - It also raises `ActivationRequested`, so the window comes to the front.
  - The first copy's own arguments (Ondine started by opening a `.torrent` while it wasn't running) are kept as `InitialRequests`; Task 12 adds them once the window is shown and the kill switch has made its first check.
  - As built: `SingleInstanceService.Claim(name, args, currentFolder)` returns null in the second copy. The second copy makes relative paths full before forwarding them, as wxKit asks. The events are raised only after `Listen()`, which `Program` calls in `Application.Run`'s start-up action once the handlers are added; copies started before then wait (wxKit can't post to the GUI thread before `Run`). `ActivationRequested` is raised for every forwarded message except one holding only `--minimized`, so an autostart while Ondine already runs doesn't pop the window up; `ArgumentsReceived` only when there is something to add or report. `Program` claims before it configures logging, so a second copy doesn't open the first copy's log files (a claim that fails is logged and exits with `ExitCode.Error`); for now `ActivationRequested` calls `MainWindow.BringToFront`, and `--minimized` minimizes the window before it's shown (the tray part is Task 15's).
- [x] Write `AutostartService` (implementing `IAutostart`): the `HKCU\Software\Microsoft\Windows\CurrentVersion\Run` value `Ondine` = `"<exe>" --minimized`, written or removed to match the setting. `--minimized` starts in the tray when close to tray is on, otherwise minimized.
  - As built: `AutostartService(exePath, keyPath)` for tests, `AutostartService()` for the running copy; `Apply(enabled)` returns false and logs when Windows refuses, and rewrites a value that points at another folder. `Program` calls `Apply(settings.General.StartWithWindows)` at startup, so the entry follows the installed program.
- [x] tests for `InputParser`: one magnet link, several links, text with no magnet link, a mixed file list, `.torrent` names in upper case, an empty clipboard, and `--minimized` neither added nor counted.
- [x] tests for `SingleInstanceService`: with a unique instance name per test, a second claim forwards its arguments, the first raises `ArgumentsReceived` with the parsed requests and `ActivationRequested`, and the first copy's own arguments land in `InitialRequests`.
- [x] tests for `AutostartService`, against a test registry key: write, remove, and an exe path that contains spaces.

### Task 10: Localization pipeline and language switching

#### Files
- Create: `src/Ondine/locale/Ondine.pot`, `src/Ondine/locale/{ru,uk,fr,he,de}/Ondine.po`
- Create: `src/Ondine/locale/scripts/Check-Catalogs.ps1`, `src/Ondine/locale/README.md`
- Create: `src/Ondine/Utils/LanguageList.cs`, `src/Ondine/Utils/InterfaceLanguage.cs`
- Modify: `src/Ondine/Ondine.csproj`, `src/Ondine/Program.cs`, `.github/workflows/dotnet.yml`
- Create: `tests/Ondine.Tests/Localization/TranslationCatalogTests.cs`, `tests/Ondine.Tests/Localization/PoCatalog.cs`, `tests/Ondine.Tests/Localization/LanguageListTests.cs`, `tests/Ondine.Tests/Localization/CatalogLoadingTests.cs`
- As built: also `tests/Ondine.Tests/Localization/PoEntry.cs`, `PoEntryBuilder.cs` and `InterfaceLanguageScope.cs` (puts the translations, direction and cultures back after a test); `CLAUDE.md`'s localization section.

#### Steps
- [x] In the project file:
  - `<WxKitTranslationDomain>Ondine</WxKitTranslationDomain>`, so the embedded catalogs are named after `App.Name`, not the assembly name `ondine`.
  - `WxKitPoDirectory`/`WxKitTranslationTemplate` set to `locale` and `locale/Ondine.pot`.
  - One `WxKitCatalog` item per language (`locale/<code>/Ondine.po`).
- [x] Generate the catalogs: first `dotnet build -t:WxKitExtract` writes `locale/Ondine.pot`, then `msginit` makes each language's `.po` from it, with no translations yet. They're filled in Task 18.
- [x] Write `LanguageList` (the supported codes en, ru, uk, fr, he, de and their native names via `LanguageInfo.Find`).
- [x] Write `Utils/InterfaceLanguage.cs` with `Apply(string language)`, used at startup and again when Settings changes the language (Task 16):
  - Call `Translations.Use(App.Name, language)` with the settings value ("System" → null).
  - Set `Application.LayoutDirection` from the language.
  - Set `CultureInfo.CurrentCulture`, `CurrentUICulture`, `DefaultThreadCurrentCulture` and `DefaultThreadCurrentUICulture` from the language ("System" means the operating system's culture), so numbers and dates follow it. `UILocale` can't be set (see Context).
  - As built: `Apply` returns the language in use. It does what `Translations.Use` does step by step, with an `EmbeddedTranslationsLoader` over `ondine.dll`: `Use`'s own loader reads the entry assembly, which in tests is the test program, so no catalog would load there. For "System", the language in use is the loaded catalog's `Language` header, English when none loaded: wxKit's `GetBestTranslation` calls wxWidgets' `GetBestAvailableTranslation`, which leaves out English (it has no catalog), so on a Windows preferring English and then French it said French while the text was English (a test on the machine's own preferences caught it). "System" takes the format culture from `GetUserDefaultLocaleName` and the UI culture from `GetUserDefaultUILanguage`, since `CurrentCulture` no longer is the system's once a language was applied. `LanguageList.Resolve` maps a setting to a supported code (`ru-RU` → `ru`) or null for "System", empty or unshipped values.
- [x] In `Program.cs`, call `InterfaceLanguage.Apply` before any window is created.
- [x] Write `Check-Catalogs.ps1`, which fails on any fuzzy entry and on a `.po` missing for a supported language. Add the pinned gettext download (from PlanCake's workflow) and this script to CI before the build. Write `locale/README.md` covering extracting (`dotnet build -t:WxKitExtract`), updating (`-t:WxKitUpdateCatalogs`), adding a language, and the «папка» rule for Ukrainian.
- [x] tests:
  - After sic's `TranslationCatalogTests`: no fuzzy entries, and every supported language has a catalog. Accelerators are already checked by the build's WXKIT warnings, which are errors here.
  - `CatalogLoadingTests`: after `InterfaceLanguage.Apply("de")`, `Translations.Current.IsLoaded(App.Name)` is true and `CultureInfo.CurrentCulture` is German, for every supported language except English; applying "he" and then "en" flips `Application.LayoutDirection` and back. Once Task 18 has run, also check that a known menu string comes back translated.
  - `LanguageList`.
  - As built: the catalog tests also check that each catalog has every template string, and skip "no empty translations" and "a known string comes back translated" until Task 18. wxWidgets has no Hebrew catalog (`wxstd`), so its stock labels stay English in Hebrew; `CatalogLoadingTests` expects `wxstd.mo` for the other four only.

### Task 11: The main window and the torrent list

#### Files
- Create: `src/Ondine/Ui/TorrentListModel.cs`, `src/Ondine/Ui/TorrentListView.cs`, `src/Ondine/Ui/Formatting.cs`, `src/Ondine/Ui/Columns.cs`, `src/Ondine/Ui/ColumnId.cs`, `src/Ondine/Ui/StatusBarText.cs`, `src/Ondine/Ui/ColumnsDialog.cs`, `src/Ondine/Ui/ColumnChoices.cs`
- Create: `src/Ondine/Ui/ListFilter.cs`, `src/Ondine/Ui/SortDirection.cs`, `src/Ondine/Ui/MainWindowHost.cs`, `src/Ondine/Ui/AboutInfo.cs`
- Modify: `src/Ondine/Ui/MainWindow.cs`
- Create: `tests/Ondine.Tests/Ui/TorrentListModelTests.cs`, `tests/Ondine.Tests/Ui/FormattingTests.cs`, `tests/Ondine.Tests/Ui/StatusBarTextTests.cs`, `tests/Ondine.Tests/Ui/ColumnChoicesTests.cs`, `tests/Ondine.Tests/Ui/ColumnsDialogTests.cs`, `tests/Ondine.Tests/Ui/AboutInfoTests.cs`
- Modify: `tests/Ondine.Tests/Ui/MainWindowTests.cs`
- As built: also `Ui/ListSelection.cs` (the rows to focus and select), `Ui/ColumnChoice.cs`, `Ui/Announcer.cs` (wraps a window's `LiveRegion` and keeps the last message, so tests can check announcements), `Ui/MenuLevel.cs` (each menu level's labels, read back from wxWidgets, for the mnemonic tests); `Program.cs` (the host, the activation through `host.Current`, and a re-sort once the restore ends); tests `Ui/MainWindowHostTests.cs`, `MainWindowFixture.cs`, `FakeTorrentService.cs`, `FakeKillSwitchState.cs`, `FakeMeteredState.cs`, `TemporarySettings.cs`, `Torrents.cs`.

#### Steps
- [x] Write `TorrentListModel`, plain logic with no wxKit, which takes a new snapshot each second:
  - Keeps the row order stable: in added order, or by the user's chosen column and direction (`AppSettings.View.SortBy`, a `ColumnId` or null for added order, and `SortDirection`).
  - Re-sorts only when `Sort(column)` is called; a changing value never moves a row by itself. New torrents are appended at the end until the next sort.
  - Applies the Show filter (`ListFilter`: All, Downloading, Seeding, Paused, WithErrors). Downloading includes Fetching details, Checking and Queued torrents that aren't complete; Seeding, complete ones that run or are queued; Paused, Paused, Paused (metered network) and Blocked by VPN; With errors, Error. A torrent whose status changes may leave or join the filtered rows; the focus then moves as for a removed row.
  - Remembers the focused and selected Ids.
  - Returns the indexes to restore after an update, including when the focused torrent was removed (focus moves to the next row, or the previous one at the end).
  - As built: when the focus moves off a vanished torrent and nothing else stays selected, the new row is selected too. Equal values keep the added order either way; an unknown time left sorts last; added order descending is newest first. Since the last session's torrents are restored after the window opens, `Program` calls `MainWindow.SortAsSaved` once the restore ends, so the saved sort covers them.
- [x] Write `Formatting`: sizes and speeds in 1024-based units written KB, MB, GB and KB/s, percentages, time left (unknown shows as "Unknown") and ratios in the interface language's culture, plus the status words through `_()`. Write `Columns`: the column definitions with their `_()` headings, in the order and visibility from `AppSettings.View`. Every column is created with width -2 (fit the heading), so no heading is cut off while the list is empty; the Name column is widened to fit its longest name after each refresh that adds a torrent.
  - As built: wxKit 0.1.1's `AppendColumn` defaults to width -1 (wxWidgets gives such a column a fixed 80 pixels), not -2, so `Columns.FitHeading` (-2) is passed explicitly; with -1 the width tests fail. Name is always the first column (`Columns.Arrange`). Seeds and Peers show "3 of 120" when a tracker gave the swarm's count; time left is empty for a complete torrent; a magnet's size is "Unknown" while its details are fetched; an error shows "Error: <reason>". `Formatting.Size` is the engine's `EngineText.Size`, so the list and the space messages agree.
  - As built after Task 17: fitting the headings alone cut values short ("Downloading", "5.76 GB", "12 of 340" and "Unknown" ended in an ellipsis while the list had room). Each column but Name is now also widened to fit `Columns.Samples`, the widest values it typically shows in the interface language: every status word, 1023, 99.9 and 9.99 in each size and speed unit (bytes to TB, KB/s and MB/s), "9,999 of 9,999", the time left in each pair of units with numbers taking every plural form, "Unknown", "99.9%" and "99.99". `TorrentListView` measures them with the list's font plus 16 DIP for the cell's margin (the native autosize needs between 6 and 12) after fitting the headings, so it applies whenever the columns are set: a new or rebuilt window (a language change) and every change of the shown columns or their order. Exact widths don't stretch the last column. `MainWindowTests.NoSampleValue_IsCutOff_InAnyLanguage` compares each column, in all six languages, with the width the list view's own autosize (`LVSCW_AUTOSIZE`) gives the samples and the sample torrents' cells. With every default column the list now scrolls sideways in a new window; nothing in it is cut short.
- [x] Write `TorrentListView`, a virtual `ListView` (`Report | Virtual`):
  - `OnGetItemText` reads from the model.
  - Preceded by a `StaticText` "Torrents", with `SetAccessibleName("Torrents")` as well. With a filter other than All, both say what's shown: "Torrents: Seeding".
  - A 1-second `Timer` takes the snapshot, updates the model, calls `SetItemCount` and `RefreshItems`, and restores focus and selection.
  - A column click sorts by that column, ascending, and a second click on the same column reverses it. The choice is saved in `AppSettings.View`, and announced: "Sorted by Size, descending".
  - `ItemActivated` (Enter or double-click) opens Details.
  - As built: `ItemActivated` is wired by Task 14, with the Details dialog. The column click and its announcement live in `MainWindow.SortByColumnAt`, which also checks the Sort by menu's radio items. Fixed before Task 15: wxWidgets raises `ItemActivated` for Enter and Space, and only while a row is selected, so `TorrentListView` takes Enter in its own `KeyDown` and raises `RowOpened` for the focused row whether or not it is selected, lets Space go on to select the row and drops the `ItemActivated` it brings, and passes a double-click through; `MainWindow` opens Details on `RowOpened`. A column appended with "fit the heading" while it is the last one stretches over the whole list (Name came out 504 pixels wide in a new window, 1304 after the columns changed), so `SetColumns` appends every column, then fits each to its heading with a spare column last, which it then deletes; `ColumnsDialog` sets its one column's width exactly after filling it, so it was not affected; `AddTorrentDialog` (Task 12) was (its File column came out 504 pixels wide), and now sets both of its columns' widths exactly from their text.
- [x] Write `MainWindowHost`, which owns the current `MainWindow`. Everything outside the window that needs it (the notifier, the tray, the hotkey, the single-instance activation) asks the host for `Current` instead of keeping a reference, so the window can be rebuilt for a language change (Task 16). `MainWindow.Dispose` unsubscribes every handler it added to the engine, kill switch, metered and single-instance events, and stops its timer.
  - As built: wxKit 0.1.1 windows have no `Dispose` and no destroy hook (`EvtHandler.OnDestroyed` is `private protected`; no destroy event is bound), so `MainWindow` implements `IDisposable` itself: `Dispose` removes the handlers, stops the list's timer and destroys the window; closing the window does the same in its `Closing` handler before letting it close. Posted handlers also check the window is still alive, and a post after the event loop ended is dropped. `MainWindow` has no single-instance handlers: `Program` subscribes `ActivationRequested` and asks `host.Current`. `Rebuild` makes the new window first (same place, size, maximized, minimized and shown state, focus on the same torrent), then disposes the old one; tests prove only the new window's handlers remain.
- [x] Give `MainWindow` its status bar, menus and event wiring:
  - **Status bar:** total speeds and counts (`StatusBarText`), plus a `LiveRegion` for announcements. With a filter, it says "Showing 3 of 12". The VPN state is shown only while the kill switch is on; with it off, the status bar says nothing about a VPN. While the network is metered and torrents are paused for it, it says so.
  - **File menu:** Open torrent file… (Ctrl+O), Settings… (Ctrl+,), Exit (Ctrl+Q). Ctrl+V has no menu item, as in SIC!: the main window handles it as a key, and the manual names it.
  - **Torrent menu:** Pause or resume (Ctrl+P), Remove… (Delete), Details…, Open download folder (Ctrl+E), Pause all, Resume all. Details… has no accelerator, so Enter isn't captured across the window; the list's `ItemActivated` handles Enter.
  - **View menu:** a Show submenu (radio items: All, Downloading, Seeding, Paused, With errors; the choice is saved in `AppSettings.View.Filter` and announced, "Showing Seeding, 3 torrents"), a Sort by submenu (radio items: Added order, then each visible column; and Ascending/Descending), and Columns… (opens `ColumnsDialog`). A menu with a single item is never allowed.
  - **Help menu:** User manual (F1), Check for updates, About (Shift+F1). User manual and Check for updates stay disabled until Tasks 21 and 20 wire them.
  - **About:** `AboutBox.Show` with an `AboutInfo` built by plain logic: the name, the version (from the assembly's informational version), "Copyright © Oire Software", the Apache 2.0 license line, and the website `https://ondine.oire.dev`.
  - The Torrent menu items are wired in Tasks 13 and 14.
  - Every handler of `ITorrentService`, `IKillSwitchState` and `IMeteredState` events goes through `Application.Post`.
  - As built: menu items not wired yet (Open torrent file, Settings, the Torrent menu, User manual, Check for updates) are disabled until their task wires them. The Sort by mnemonics are fixed per column (`Columns.MenuLabel`) and differ from Added order, Ascending and Descending. Changing the columns rebuilds the View menu with `MenuBar.Replace`; wxKit 0.1.1 can't free the menu it hands back, so that small menu stays allocated. The status bar has three fields (counts, speeds, network). About puts the license line under the description, since a license of its own makes wxWidgets' generic About box show it in a collapsed pane.
  - As built after the manual review: a row above the list's label holds "&Show:" and a `Choice` with All, Downloading, Seeding, Paused and With errors (`Formatting.FilterName`, the order of View, Show), then an "&Add torrent file..." button that runs `OpenTorrentFilesAsync`, as File, Open torrent file does. The box and View, Show follow each other both ways through `ShowFilter`, which saves the filter, so a pick in the box is announced like the menu's ("Showing Paused, 1 torrent"), and adding a torrent the filter hides puts both back on All. The tab order is the box, the button, then the list, which still has the focus when the window opens. Their mnemonics leave the menu bar's letters alone in every language (S and A in English; Affi&cher and A&jouter in French, An&zeigen and h&inzufügen in German, where A, D, F, H and T are the menu bar's); `MnemonicTests.TheMainWindowsControls_TakeNoLetterOfTheMenuBar` checks it. Tests: `MainWindowShowBoxTests` (names and roles, the tab order with real Tab keys, the focus on opening, Down in the box, the sync both ways, the button opening the Open dialog).
- [x] Write `ColumnChoices`, plain logic: the column list with visibility and order, `Toggle`, `MoveUp` and `MoveDown`; Name can't be hidden or moved. Write `ColumnsDialog` on it:
  - A checkable `ListView` named "Columns", one row per column, with "Move &up" and "Move &down" buttons, then OK and Cancel.
  - After a move the focus stays on the moved row, and `LiveRegion` announces "Ratio moved to position 3".
  - OK saves `AppSettings.View` and rebuilds the list's columns; Cancel changes nothing.
  - As built: the dialog itself changes nothing; `MainWindow.ChooseColumns` applies `VisibleColumns` on OK, through `ShowModalDialog` (tests replace it). Hiding the sorted column puts the list back in added order. Moving past an end, or moving or hiding Name, is announced too ("Ratio is already at the bottom", "Name can't be hidden"). The list is sized from its measured rows, so every column shows without scrolling; English and Hebrew screenshots were looked at (a Hebrew capture through `WindowDC` comes out mirrored, which Task 17's screenshot helper will have to undo; and `Bitmap.SaveFile(path, BitmapType.Png)` hung the GUI thread here, leaving an empty file, while `BitmapType.Bmp` saved at once, so Task 17 should check PNG saving first).
- [x] tests for `TorrentListModel`: focus survives value changes, no automatic re-sort, explicit re-sort both ways, new torrents appended, removing the focused torrent, an empty list, each filter, and a torrent leaving the filter while focused.
- [x] tests for `AboutInfo`: the name, version, copyright and website.
- [x] tests for `Formatting`: units, zero values, unknown time left, French and Hebrew cultures.
- [x] tests for `StatusBarText` (no VPN text with the switch off, the state with it on) and `ColumnChoices` (toggle, moves at both ends, Name fixed).
- [x] GUI tests for `ColumnsDialog`: the list's name, the button mnemonics, the announcement after a move, and Cancel leaving the settings alone.
- [x] GUI tests in `MainWindowTests`:
  - The list's `AccessibilityInfo` role is a list and its name is "Torrents".
  - The headings follow `AppSettings.View`, and every column's width fits its heading text.
  - Every menu item has a mnemonic, with no duplicates per menu level, and every top-level menu has at least two items.
  - Raising `TorrentFinished` and the kill switch's `StateChanged` from a background thread, through fakes of `ITorrentService` and `IKillSwitchState`, updates the window without an unhandled exception.
  - With the Show filter set to Seeding, the list's accessible name is "Torrents: Seeding".
  - After the window is disposed, raising the fakes' events causes no unhandled exception (its handlers are gone).

### Task 12: Adding torrents from the keyboard, the clipboard, drops and other programs

#### Files
- Create: `src/Ondine/Ui/AddTorrentDialog.cs`, `src/Ondine/Ui/AddFlow.cs`
- Modify: `src/Ondine/Ui/MainWindow.cs`, `src/Ondine/Program.cs`
- Create: `tests/Ondine.Tests/Ui/AddFlowTests.cs`, `tests/Ondine.Tests/Ui/AddTorrentDialogTests.cs`
- As built: also `Ui/AddSummary.cs` (the one result), `Ui/AddPrompt.cs` and `Ui/AddChoice.cs` (what the dialog asks and answers), `Ui/AddMessages.cs` (the announcement and the refusal message), `InputParser.MagnetName` (a magnet's `dn`, for the dialog's title); tests `Ui/MainWindowAddTests.cs`, `Ui/AddCall.cs`, and `FakeTorrentService` records adds; the catalogs regenerated.

#### Steps
- [x] Write `AddFlow`, which turns `AddRequest`s into `TorrentService` calls and one result: how many were added, which were already in the list, which were invalid and why, and the Id to focus.
  - As built: `AddFlow.AddAsync(ParsedInput, folder, prompt)` adds one torrent at a time and returns an `AddSummary` (added, already present, refused with their `AddResult`s, the ignored count, the ones skipped with Cancel). The focus goes to the first added torrent, else to the first that was already in the list. A service call that throws refuses only that torrent ("Can't add <file>."), and is logged. The prompt is a `Func<AddPrompt, AddChoice?>`, so `AddFlow` stays free of wxKit windows; a torrent file is read with `ReadTorrentFileAsync` before its dialog, and one that can't be read is refused without a dialog. Awaits resume on the GUI thread, where the dialogs are shown.
- [x] Wire the four ways in to `AddFlow`:
  - **Ctrl+V:** `Clipboard.HasFiles`/`GetFiles` first, then `HasText`/`GetText`, through `InputParser`.
  - **Ctrl+O:** a `FileDialog` with `Open | FileMustExist | Multiple` and a `*.torrent` filter.
  - **Dropping:** `DragAcceptFiles(true)` and the `DropFiles` event.
  - **Other programs:** `SingleInstanceService.ArgumentsReceived` (through `Application.Post`), and `ActivationRequested` raising the window.
  - **Ondine's own start:** `SingleInstanceService.InitialRequests`, added once the window is shown and the kill switch has made its first check (so with the switch on and the VPN down they wait as Blocked by VPN).
  - As built: Ctrl+V is the frame's `CharHook` (every other key is skipped on), reading the clipboard through `MainWindow.ClipboardInput`, which tests replace so the real clipboard is left alone; with nothing to add it announces "The clipboard has no magnet link or torrent file." File, then Open torrent file is enabled. The frame, its panel and the list all accept dropped files, since Windows hands a drop to the nearest window that accepts them. `Program` makes one `AddFlow` with `InitialInput` and passes it to every `MainWindow` the host builds, so a rebuilt window can't add the start-up torrents again; they're added after the start-up task (restore, metered check, the kill switch's first check) ends. Forwarded arguments are posted to `host.Current.AddAsync`.
- [x] After adding:
  - Focus and select the first added torrent.
  - Announce through `LiveRegion` (medium priority) with `_n`: "Added 3 torrents", "Already in the list: <name>", "2 items were not torrents and were skipped".
  - For invalid input, show a `MessageDialog` with the reason, and still add the valid ones.
  - For a torrent refused for lack of space, the same dialog says "Not enough disk space for <name>: needs 18 GB, 7 GB free on D:".
  - As built: one torrent added is announced by name ("Added Ubuntu 24.04"), several with `_n` ("Added 3 torrents"); several already in the list, "3 torrents were already in the list"; the sentences are joined with ". ". The refusal message (one reason, or "2 torrents couldn't be added:" and one reason per line, with an error icon) is shown before the announcement, which the dialog would otherwise cut off. A new torrent the Show filter hides switches the list to All, quietly, so the focus can land on it.
- [x] Write `AddTorrentDialog`, shown only when "Ask where to save and which files" is on:
  - **When several are added at once:** one dialog per torrent, in turn. Its title names the torrent and its position ("Add torrent 2 of 3"), and Cancel skips only that torrent.
  - **Fields:** a save folder (a text field with a Browse… button), and, for `.torrent` files, a checkable `ListView` of the files with sizes, from `ReadTorrentFileAsync`. The unchecked ones are passed as `skippedFiles`.
  - **Magnet links** show only the folder, because their file list isn't known until the metadata arrives.
  - OK and Cancel; Escape cancels.
  - As built: the title is "Add torrent: <name>", or "Add torrent 2 of 3: <name>" when several are added; a magnet is named by its `dn`, else "Magnet link". The file list has File and Size columns, every file checked, sized from its rows (up to ten). OK with no folder, or with no file checked, stays open and announces what's missing ("Choose a folder to save in.", "Choose at least one file to download."). Browse opens a `DirDialog` at the folder in the field. English and Hebrew screenshots were looked at through a scratch test (not committed).
- [x] tests for `AddFlow`, with a fake `ITorrentService`: all added, a mixture with duplicates and invalid items, nothing usable, a torrent refused for space, the focus target, skipped files reaching `AddTorrentFileAsync`, and the initial requests added once.
- [x] GUI tests for `AddTorrentDialog`: every field has a label and an accessible name, the title shows the position, and Escape maps to Cancel.

### Task 13: Pause, resume, remove, open the folder, and the context menu

#### Files
- Create: `src/Ondine/Ui/RemoveConfirmation.cs`, `src/Ondine/Ui/RemoveChoice.cs`, `src/Ondine/Ui/TorrentActions.cs`
- Modify: `src/Ondine/Ui/MainWindow.cs`
- Create: `tests/Ondine.Tests/Ui/RemoveConfirmationTests.cs`, `tests/Ondine.Tests/Ui/TorrentActionsTests.cs`
- As built: also `Ui/ToggleAction.cs` (Pause or Resume); tests `Ui/MainWindowActionsTests.cs`, `Ui/ShownMessage.cs`, `Ui/WindowMessages.cs` (sends `WM_COMMAND` and `WM_CONTEXTMENU`, so menu choices and the context menu key go through wxWidgets' own handling), and `FakeTorrentService` records pauses, resumes and removals; the catalogs regenerated.

#### Steps
- [x] Write `TorrentActions`, plain logic, which decides what Ctrl+P does and what to announce:
  - **Choosing pause or resume:** if every selected torrent is held (Paused, Paused (metered network), Blocked by VPN, or Error for lack of space) or Queued, resume them; otherwise pause them all.
  - **Announcements** (medium priority): "Paused <name>", "Resumed <name>", or "Paused 3 torrents" for several. Removing announces "Removed <name>" or "Removed <name> and its files", or "Removed 3 torrents".
  - **While Blocked:** resuming is refused, and the announcement is "Resume blocked, your VPN is off".
  - Pause all and Resume all announce the same way.
  - As built after the manual review: Ctrl+Shift+P is Pause or resume over every torrent (`MainWindow.PauseOrResumeAllAsync`): `Toggle` over the whole snapshot, whatever the Show filter hides, then Pause all or Resume all with their own announcements and error boxes. It has no menu item: the Pause all and Resume all items stay as they were, and a menu accelerator needs an item of its own, so the window takes the key in its `CharHook`, as it takes Ctrl+V, wherever the focus is (`IsPauseOrResumeAllKey`). Tests in `MainWindowActionsTests`: the key and only it, no menu shortcut for it, pausing when any torrent runs (one the filter hides included), resuming when none does, twice in a row, the kill switch's refusal, a failure's error box, and an empty list.
  - As built: the Torrent menu acts on the selected torrents, else the focused one; with neither it announces "No torrent is selected.", and Pause all or Resume all on an empty list "There are no torrents.". Every Error counts as stopped, not only a lack of space: the service's resume clears any error and starts the torrent again, which is what a stopped torrent's Ctrl+P should do. Several torrents are resumed one by one, and the first refusal by the kill switch ends it. A resume that still doesn't fit says "Can't resume Debian: not enough disk space" after what did resume; Resume all tells which from the torrents left in Error. A service call that throws is logged, and shown in an error box ("Can't pause A.", one name per line for several) before the announcement of the rest. Several removed with their files: "Removed 3 torrents and their files".
- [x] **Remove (Delete):** `RemoveConfirmation` builds a `MessageDialog` with `YesNoCancel`:
  - The message asks "Do you really want to remove Ubuntu 24.04?" for one torrent. For several it asks "Do you really want to remove these 3 torrents?" followed by their names, one per line (the first 10, then "and 4 more").
  - `SetYesNoCancelLabels` gives "&Remove, keep files", "Remove and &delete files" and "Cancel".
  - The default button is the one that keeps the files. Escape and the close button mean Cancel.
  - The result is mapped to an enum and passed to `RemoveAsync`.
  - As built: no icon is set; wxWidgets gives a Yes/No question its question icon. The caption is "Remove torrent" or "Remove torrents"; a torrent with no name yet is "a torrent" in the question and "Name not known yet" in the list of names.
- [x] **Open download folder (Ctrl+E):** `Desktop.Open(folder)`. A missing folder shows an error.
  - As built: the focused torrent's folder, else the first selected one's, else the default download folder. A missing folder shows "The folder D:\Gone doesn't exist.", and one Windows can't open "Can't open the folder ….", both in an error box; `MainWindow.OpenFolder` is the seam tests replace.
- [x] **Context menu:** the context menu key and right-click (the `ContextMenu` event) open a popup with the Torrent menu's items, positioned at the focused row.
  - As built: one popup menu per window, built once with the menu bar's own `AddTorrentItems`, since wxKit 0.1.1 frees a menu only when a menu bar owns it; `MenuLevels` lists it as "Context menu" for the mnemonic tests. wxKit 0.1.1 hands the `ContextMenu` event over as a plain `CommandEvent`, without the mouse position, so the popup always opens under the focused row (scrolled into view), or at the list's top left when no row has the focus. `MainWindow.ShowPopupMenu` is the seam tests replace, since the popup waits for the user. Details stays disabled, on both menus, until Task 14, which enables and wires it.
- [x] tests for `TorrentActions`: all paused, a mix of paused and running, block-paused and queued torrents counting as paused, a single torrent, several, resume refused while Blocked, and the removal announcements.
- [x] tests for `RemoveConfirmation`, building the dialog on the GUI thread without showing it:
  - The message for one torrent, for several, and for more than 10.
  - The labels.
  - The button ids map to Keep, Delete and Cancel.
  - The style includes `Cancel`, so Escape returns the Cancel id.

### Task 14: The Details dialog

#### Files
- Create: `src/Ondine/Ui/DetailsDialog.cs`
- Modify: `src/Ondine/Engine/TorrentService.cs` and `ITorrentService.cs` (add `GetDetailsAsync(id)` and `GetPeersAsync(id)` returning Ondine records)
- Create: `src/Ondine/Engine/TorrentDetails.cs`, `src/Ondine/Engine/TrackerDetails.cs`, `src/Ondine/Engine/FileDetails.cs`, `src/Ondine/Engine/PeerDetails.cs`
- Create: `tests/Ondine.Tests/Ui/DetailsDialogTests.cs`, `tests/Ondine.Tests/Engine/TorrentDetailsTests.cs`
- As built: also `Engine/TrackerStatus.cs`, `Engine/PeerDirection.cs`, `Engine/DetailsMapper.cs` (MonoTorrent's view to the records), `Engine/FilePathComparer.cs`; `Ui/Formatting` (dates, tracker statuses, directions, Yes/No), `Ui/TorrentActions` (the two messages), `Ui/MainWindow.cs`; tests `Ui/MainWindowDetailsTests.cs`, `FakeTorrentService` (details and peers, `PeerReads`), `WindowMessages.ClickButton`/`PressKey`, `TestTorrents.CreateWithAsync` (a comment); the catalogs regenerated.

#### Steps
- [x] Add `TorrentDetails` to `Engine/`:
  - General: folder, size, added date, info hash, comment, and tracker status per tracker.
  - Files: path, size, progress. The path is the full path inside the torrent (`Season 1/Extras/Interview.mkv`), so files in nested folders keep their place; the list is sorted by path, so each folder's files sit together. A folder tree may come later.
  - Peers: address, client, direction, progress, down and up rate, seed or not.
  - As built: `GetDetailsAsync` gives null and `GetPeersAsync` an empty list for an Id that isn't there. The size is the wanted files' size, as in the list; skipped files are marked (`IsSkipped`). Paths keep MonoTorrent's separator, a backslash on Windows, and sort one folder name at a time in the current culture, ignoring case. Trackers come tier by tier with Ondine's own `TrackerStatus` (Not contacted yet, Connecting, Working, Offline, Invalid response) and the tracker's failure or warning message. Peers are sorted by address ("203.0.113.5:51413", "[2001:db8::1]:6881", a web seed's URL), so a reload keeps their order; the client is MonoTorrent's `ClientApp` name, or the peer ID's short form when MonoTorrent doesn't know it.
- [x] Write `DetailsDialog`, a `Dialog` with a `Notebook` and three tabs:
  - **General:** read-only text fields, each with a label.
  - **Files:** a `ListView`.
  - **Peers:** a `ListView` that does **not** refresh by itself. F5 and a "&Refresh" button reload it and announce "Refreshed, 12 peers".
  - A Close button, which Escape also triggers.
  - As built: General has Name, Folder, Size, Added, Info hash, Comment (on one line) and Trackers (a multi-line field, one tracker per line, "udp://…/announce: Working", or "No trackers"); mnemonics N, D, S, A, H, C, T, F, P, R, with Close stock-labelled (no mnemonic on Windows). Files has File, Size and Progress ("Skipped" for a skipped file); Peers has Address, Client, Direction, Progress, Download speed, Upload speed and Seed. Each column fits its heading and its cells; a column made with "fit the heading" while it's the last fills the whole list, so the widths are set once every column is there. F5 is taken through the dialog's `CharHook` only on the Peers tab, so Escape still reaches wxWidgets; a reload changes only the cells that differ and keeps the focus and the selection on the same peers by address. `AffirmativeId` and `EscapeId` are Close. English and Hebrew screenshots and a layout check (inside the page, no overlaps, no clipped label) were looked at through a scratch test (not committed).
- [x] Open it from the list's `ItemActivated` or Torrent → Details…; the title is the torrent's name.
  - As built: Details is enabled on the Torrent menu and the context menu. It shows the focused torrent, else the first selected; with neither it announces "No torrent is selected.", for one removed meanwhile "Ubuntu is no longer in the list.", and details that can't be read show "Can't show the details of Ubuntu." in an error box. Enter again while the details are read opens one dialog. wxWidgets raises `ItemActivated` for Space as well as Enter, and only on a selected row; fixed before Task 15 (see Task 11's `TorrentListView` note): Enter opens the focused row's details whether or not it is selected, a double-click still does, and Space only selects. Tests send real `WM_KEYDOWN`, `WM_CHAR` and mouse messages.
- [x] tests for `TorrentDetails` mapping, with no peers and no trackers.
  - As built: also a skipped file, a complete torrent, a magnet link without details, a tracker, an unknown Id, a seeder and a leecher on loopback seeing each other (one upload-limited so they stay connected), and the pure mappings (paths, addresses, clients, tracker states and messages, progress).
- [x] GUI tests, with a fake `ITorrentService`:
  - The three tab names.
  - The two lists have names ("Files", "Peers").
  - Every General field has a label.
  - F5 on the Peers tab reloads the list and announces "Refreshed, 12 peers".
  - Escape closes.
  - As built: F5 is checked through `DetailsDialog.HandleKey`, since wxWidgets makes `CharHook` from its keyboard hook, which only real input reaches; the Refresh button through a real `BN_CLICKED`; Escape through `EscapeId`, `AffirmativeId` and the Close button, without showing the dialog modally. Also the title, read-only fields, the trackers, a magnet link, column widths, unique mnemonics, focus kept over a reload, a failed reload, and in `MainWindowDetailsTests` the menu command, Enter on a row (a real `WM_KEYDOWN`), several selected, nothing selected, a torrent gone and an error. JAWS reading of the dialog (skipped: not automatable). After Task 17: the real `WM_KEYDOWN` failed while Ctrl, Alt or Windows was held on the machine's keyboard (wxWidgets reads the modifiers from the keyboard's state), so `TorrentListView.HandleKey(key, modifiers)` now decides, and the tests call it with explicit modifiers; one test still sends the real message and skips itself, naming the key, while a modifier is held. Enter with Ctrl, Alt, Shift or Windows does nothing in the list, as wxWidgets' own list handling leaves Enter and Space with a modifier alone, so Alt+Enter stays free.

### Task 15: Tray icon, notifications and announcement routing

#### Files
- Create: `src/Ondine/Ui/TrayIcon.cs`, `src/Ondine/Ui/TrayTooltip.cs`, `src/Ondine/Ui/Notifier.cs`, `src/Ondine/Services/NotificationFilter.cs`, `src/Ondine/Ui/WindowToggle.cs`, `src/Ondine/Ui/WindowToggleAction.cs`
- Create: `src/Ondine/Services/SoundPlayer.cs`, `src/Ondine/Services/SoundEvent.cs`, `src/Ondine/sounds/{finished,vpn-lost,vpn-back,error,metered}.wav`
- Create: `src/Ondine/Services/HotkeyService.cs`, `src/Ondine/Services/IHotkeyRegistrar.cs`, `src/Ondine/Utils/Hotkey.cs` (parsing and formatting "Ctrl+Alt+Shift+O"), `src/Ondine/Services/ToastShortcut.cs`
- Modify: `src/Ondine/Ui/MainWindow.cs`, `src/Ondine/Program.cs`, `src/Ondine/Ondine.csproj` (copy `sounds/` to the output), `THIRD-PARTY-NOTICES.txt`
- Create: `tests/Ondine.Tests/Services/NotificationFilterTests.cs`, `tests/Ondine.Tests/Ui/NotifierTests.cs`, `tests/Ondine.Tests/Ui/TrayTooltipTests.cs`, `tests/Ondine.Tests/Services/ToastShortcutTests.cs`, `tests/Ondine.Tests/Services/HotkeyServiceTests.cs`, `tests/Ondine.Tests/Utils/HotkeyTests.cs`, `tests/Ondine.Tests/Services/SoundFilesTests.cs`
- As built: also `Services/NotificationDecision.cs`, `Services/ISoundPlayer.cs`, `Services/WindowProcedure.cs` (the hidden window's procedure, a delegate), `Utils/HotkeyModifiers.cs`, `Ui/INotificationSink.cs`, `Ui/ToastSink.cs` (the real sink, over `NotificationMessage`), `Ui/IAnnouncer.cs` (which `Announcer` implements), `Ui/HotkeyHandler.cs` (the key from the settings, its announcement, and what pressing it does); `Ui/MainWindowHost.cs` (`HideOnClose`, `Exiting`); the catalogs regenerated; tests `Ui/WindowToggleTests.cs`, `Ui/HotkeyHandlerTests.cs`, `Ui/TrayIconTests.cs`, fakes `FakeNotificationSink`, `FakeSoundPlayer`, `FakeAnnouncer`, `FakeHotkeyRegistrar`. The test namespace `Oire.Ondine.Tests.Utils` made `SettingsServiceTests` spell out `Oire.Ondine.Utils.Constants.App`.

#### Steps
- [x] Write `NotificationFilter`, plain logic that decides for each event whether to show a notification, using the settings and the event kind:
  - Background events: finished, VPN lost, VPN back, error, paused for a metered network.
  - User-action feedback always goes to `LiveRegion` and never to a notification.
  - Toasts and sounds are separate: with toasts off and sounds on, the sound still plays; with an event turned off, neither happens.
  - As built: `SoundEvent` is the event kind as well as the sound. `Decide(NotificationSettings, SoundEvent)` returns a `NotificationDecision` (`IsEnabled`, `ShowNotification`, `PlaySound`); an event that's on is also announced in the window, so with toasts and sounds both off the window still says it.
- [x] Write `ToastShortcut.Resolve(commonPrograms, userPrograms, exists)`, pure: the all-users Programs folder's `Oire\Ondine.lnk` when it exists (an installation for all users), otherwise the user's own. Since wxWidgets creates a missing shortcut (see Context), `UseToasts` needs to know where the installer's own is, and whether it's there.
  - As built: `Resolve()` with no arguments reads Windows' own Programs folders. A run of a build that was never installed makes the user's `Oire\Ondine.lnk`, pointing at that build, as wxWidgets does; the installer (Task 19) replaces it.
- [x] Write `Notifier`, which sends notifications through small interfaces (a notification sink, an announcer, a sound player), so tests can use fakes:
  - At startup, `NotificationMessage.MswUseToasts(ToastShortcut.Resolve(...), App.AppUserModelId)` once.
  - Notifications are disposable `NotificationMessage`s, and "VPN lost" gets the warning icon.
  - With sounds on, each background event also plays its sound through `SoundPlayer`.
  - In-window feedback goes through `LiveRegion`: high priority for VPN lost, medium otherwise.
  - Every kill switch change also updates the status bar.
  - As built: `ToastSink.UseToasts` makes the `MswUseToasts` call, from `Program`, so tests never touch the Start menu. Freeing a toast leaves it in the notification center (wxWidgets' toast code doesn't hide it), so `ToastSink` keeps the last ten and frees the older ones. Errors get the error icon. The announcement goes to the main window only while it's in front (shown, not minimized, the foreground window: `MainWindow.IsInFront`); a toast and its sound happen either way. "VPN lost" is a block after protection, "VPN back" protection after a loss, so the block the kill switch starts in, and its first protection, say nothing; the state is read when the event is raised, so quick changes are told in order. Metered: "Paused: metered network" when the network turns metered and torrents did pause for it, "Resumed" when it isn't metered any more. The status bar already follows every kill switch change through `MainWindow`'s own handler, so the notifier leaves it alone. Messages: "Ubuntu finished downloading.", "Ubuntu stopped with an error: Not enough disk space.", "WireGuard is not connected. Torrents are stopped until the VPN is back." (announced "VPN lost. Torrents stopped."), "Ondine is protected by the VPN again."
- [x] Write the sounds:
  - Pick five short sounds (under a second) from Kenney's CC0 "Interface Sounds" and "UI Audio" packs (https://kenney.nl/assets): something bright for finished, a falling or alarm-like one for VPN lost, a rising one for VPN back, a short buzz for errors, and a soft one for metered. Convert each from Ogg Vorbis to 16-bit PCM WAV with ffmpeg, name it after the event, and credit it in `THIRD-PARTY-NOTICES.txt` with the original file name, the pack, the address, the author and CC0. The user listens to them in the screen reader pass and may swap any.
  - If downloading the packs or running ffmpeg isn't possible (no network, or ffmpeg missing and the install refused), stop and give the user the command to run (`winget install Gyan.FFmpeg`) instead of shipping silence.
  - `SoundPlayer.Play(SoundEvent)` plays `sounds\<event>.wav` from the app folder through `PlaySound` with `SND_FILENAME | SND_ASYNC | SND_NODEFAULT`, so it never blocks and a missing file stays silent (logged once).
  - As built: finished is `confirmation_002.ogg`, VPN lost `error_006.ogg` (falling), VPN back `maximize_009.ogg` (rising) and error `error_008.ogg`, all from Interface Sounds 1.0; metered is `switch4.ogg` from UI Audio, the quietest there. Chosen by length and by how their pitch moves (ffmpeg's spectral centroid, first half against second), not by ear: each lasts 0.14 to 0.54 seconds. Converted with `ffmpeg -map_metadata -1 -fflags +bitexact -c:a pcm_s16le`, keeping their 44.1 kHz rate. `Ondine.csproj` copies `sounds\*.wav` next to the exe, and so to the tests' folder. Listening to them (skipped: not automatable; the user's screen reader pass).
- [x] Write `Hotkey` (parsing and formatting "Ctrl+Alt+Shift+O"; a combination needs at least one of Ctrl and Alt) and `HotkeyService`, the global show/hide key, implementing `IHotkeyRegistrar`:
  - It creates a message-only window (`CreateWindowEx` with `HWND_MESSAGE` and its own window procedure, kept alive in a field) on the GUI thread; wxWidgets' message loop dispatches its messages. `RegisterHotKey` on that window, `WM_HOTKEY` raises `Pressed`.
  - `Register(Hotkey)` replaces the current key; a failure (another app owns it) is logged and announced once: "Ctrl+Alt+Shift+O is taken by another program". An empty hotkey registers nothing.
  - `Pressed` goes to `WindowToggle.Decide(isVisible, isMinimized, isForeground, closeToTray)`, plain logic: if the main window (`MainWindowHost.Current`) is hidden, minimized or not in front, show it, restore it and bring it to the front with the focus in the list; if it's already in front, hide it (to the tray when close to tray is on, otherwise minimize it).
  - Disposed on exit, which unregisters the key.
  - As built: `Hotkey` is a record of `HotkeyModifiers` (Windows' own MOD_ values) and a virtual-key code, written Ctrl, Alt, Shift, Win, then the key: a letter, a digit, F1 to F24, Space, Page Up and Down, Home, End, the arrows, Insert or Delete. `TryParse` ignores case and spaces and takes "Control" and "Windows" too; empty text is no key. The window is one of Windows' own "Message" class with its procedure replaced (`SetWindowLongPtr`), so no window class or struct is registered; keys are registered with `MOD_NOREPEAT`. `Register` frees the old key first, so it's gone even when the new one is taken. The announcement lives in `Ui/HotkeyHandler`, which `Program` makes with the key from `GeneralSettings.ShowHideHotkey` ("Ctrl+Alt+Shift+O is taken by another program."; a setting that isn't a key registers none and is logged); it also runs `WindowToggle` on the current window, the foreground read through `GetForegroundWindow`. `MainWindow.ShowAndFocus` brings the window to the front with the focus in the list.
- [x] Write `TrayIcon` (`TaskBarIcon`):
  - Menu: Show, Pause all, Resume all, Exit.
  - The tooltip text comes from `TrayTooltip`, plain logic: "Ondine: <VPN state>, <n> downloading" while the kill switch is on, and "Ondine: <n> downloading" while it's off.
  - A double click shows the window (`MainWindowHost.Current`).
  - **Close to tray** is owned here: when the setting is on, closing the main window hides it to the tray instead of exiting; Exit in the File or tray menu always exits.
  - Started with `--minimized` (`SingleInstanceService.StartMinimized`, Task 9) and close to tray on, Ondine starts hidden in the tray instead of minimized; Task 9's `Program` only minimizes it.
  - The icon is disposed on exit.
  - `SetCloseToTray(bool)` and `RebuildMenu()` are what Settings calls (Task 16).
  - As built: the menu is "&Show Ondine", "&Pause all", "&Resume all", "E&xit"; Pause all and Resume all go through the current window's own, which announces them. The tooltip is brought up to date every two seconds and on every kill switch change (through `Application.Post`), cut to 127 characters. The icon is wxWidgets' "go down" art until Ondine has its own. Close to tray goes through the host: `TrayIcon` sets `MainWindowHost.HideOnClose`, which every window the host makes asks in its `Closing` handler (a close that can't be vetoed, when Windows ends the session, still closes); `MainWindow.Exit` (File, then Exit, and the tray's Exit) always closes. A real close raises `MainWindow.Exiting`, which the host passes on as `MainWindowHost.Exiting` for its current window only, and the tray icon, the notifier, the toasts and the hotkey go then, on the GUI thread, so the application can end. `Program.StartBackground` makes them once the window exists. Reaching the icon with Windows+B and opening its menu from the keyboard (skipped: not automatable).
  - As built after the manual review: wxWidgets' `wxTaskBarIcon` (src/msw/taskbar.cpp) asks for `NOTIFYICON_VERSION` 3 only when it shows a balloon, and then ignores `NIN_SELECT`, `NIN_KEYSELECT` and `WM_CONTEXTMENU` (wxWidgets issue #16195); it also pops its menu up at the mouse pointer. So Enter, Space and the Applications key did nothing on Ondine's icon once a balloon had been shown, and acted like a right-click before. `TrayIcon` now uses Ondine's own icon: `Services/NotifyIconService` makes a hidden top-level window on the GUI thread (a `Static` window, subclassed as `HotkeyService`'s is, not message-only: a message-only window gets no `TaskbarCreated` broadcast and can't come to the front for a menu), adds the icon through `ITrayShell` (`WindowsTrayShell`: `Shell_NotifyIconW` with `NIF_SHOWTIP`, which version 4 needs for the tooltip), and sends `NIM_SETVERSION` with `NOTIFYICON_VERSION_4` after every add, the add after Explorer restarts (`TaskbarCreated`) included. `NIN_SELECT`, `NIN_KEYSELECT` and the double-click show the window; `WM_CONTEXTMENU` (the Applications key, Shift+F10, a right-click) opens the menu once, at the point in `wParam`, so a keyboard-opened menu appears at the icon. The menu is a native popup menu shown as Windows asks (`SetForegroundWindow`, `TrackPopupMenuEx` with `TPM_RETURNCMD`, then `WM_NULL` posted), right to left in Hebrew, with the same translated items and mnemonics; the item chosen runs through `Application.Post`, outside the window procedure Exit destroys. `NativeIcon` copies the placeholder bitmap's pixels into an `HICON`, since wxKit gives no handle. Disposing takes the icon out (`NIM_DELETE`); `Program` also calls `NotifyIconService.RemoveAll` from the terminating `UnhandledException` handler and after `Application.Run`. This icon doesn't keep the application running as wxWidgets' hidden icon window did, which changes nothing about exiting: the main window's close still ends it. Tests: `NotifyIconServiceTests` (the calls over a fake shell, real messages to the window for each event, a right-click opening one menu, negative coordinates, `TaskbarCreated`, removal, `RemoveAll` from another thread, the GUI thread, and one real icon added and taken out), `TrayIconTests` (the icon's events through to the window and the menu, Exit, Show, Pause all, Escape, Hebrew right to left), `NativeIconTests`. JAWS with Windows+B, the arrows, Enter, Space and the Applications key on the icon can only be checked by hand.
- [x] tests:
  - `NotificationFilter`: each event with notifications on and off, and each event turned off on its own.
  - `Notifier`, with fakes: each event reaches the right sink and plays its sound, no sound with sounds off, the sound with toasts off and sounds on, and VPN lost is high priority.
  - `Hotkey` parsing and formatting, and `WindowToggle.Decide` for each case.
  - `ToastShortcut.Resolve`: the all-users shortcut when it exists, the user's otherwise.
  - `SoundFilesTests`: every `SoundEvent` has its WAV in the output folder, each is a valid RIFF/WAVE file, and each has a line in `THIRD-PARTY-NOTICES.txt`.
  - `HotkeyService`, on the GUI thread: registering an unusual combination succeeds and unregisters on dispose, replacing it frees the old one, and an empty hotkey registers nothing. Sending `WM_HOTKEY` to its window raises `Pressed`.
  - `TrayTooltip` text, with the kill switch on and off.
  - As built: `NotifierTests` raise the fakes' events from thread-pool threads, and also cover errors, VPN back only after a loss, the first protection, quick changes in order, metered pauses and their resume, an event turned off, the settings read per event, no announcement while the window is behind others, and nothing told once disposed. `HotkeyServiceTests` use Ctrl+Alt+Shift+Win+F23 and F24, freed before each test ends, and also check that a key another window holds is refused and that the service can't be made off the GUI thread. `SoundFilesTests` also check the format (PCM, 16 bits, under a second). `HotkeyHandlerTests` (taken key announced, no key, a bad setting, show a hidden or minimized window, hide to the tray or minimize one in front) and `TrayIconTests` (menu mnemonics, close to tray on and off, both Exits, Show after a rebuild, Pause all and Resume all, the tooltip following the kill switch, nothing left once disposed) run on the GUI thread over fakes. No new window, so no screenshots. ondine.exe wasn't run, since that would register the real Ctrl+Alt+Shift+O; JAWS reading of the toasts and the tray (skipped: not automatable).

### Task 16: The Settings dialog

#### Files
- Create: `src/Ondine/Ui/SettingsDialog.cs`, `src/Ondine/Ui/SettingsPages/GeneralPage.cs`, `src/Ondine/Ui/SettingsPages/ConnectionPage.cs`, `src/Ondine/Ui/SettingsPages/VpnPage.cs`, `src/Ondine/Ui/SettingsPages/NotificationsPage.cs`
- Create: `src/Ondine/Ui/SettingsPages/SettingsApplier.cs`, `src/Ondine/Ui/SettingsPages/HotkeyField.cs`, `src/Ondine/Ui/FirstRunPrompt.cs`
- Modify: `src/Ondine/Ui/MainWindow.cs`, `src/Ondine/Ui/MainWindowHost.cs`, `src/Ondine/Program.cs`
- Create: `tests/Ondine.Tests/Ui/SettingsDialogTests.cs`, `tests/Ondine.Tests/Ui/SettingsApplierTests.cs`, `tests/Ondine.Tests/Ui/HotkeyFieldTests.cs`, `tests/Ondine.Tests/Ui/FirstRunPromptTests.cs`, `tests/Ondine.Tests/Ui/LanguageRebuildTests.cs`
- As built: also `Ui/SettingsPages/SettingsPage.cs` (the tabs, an enum), `FieldError.cs` (the field and the message of a check that failed), `SettingsApplyResult.cs` (saved, language changed, problems) and `PageLayout.cs` (labels, fields, notes and borders the pages share); `KillSwitch/IKillSwitchControl.cs` (`ConfigureAsync`, which `KillSwitchService` implements) and `Services/IMeteredWatch.cs` (`ConfigureAsync(bool)`, which `MeteredNetworkService` implements), so the applier's tests use fakes; `Ui/TorrentListModel.cs` and `Ui/TorrentListView.cs` (`Choose`: focus and selection by Id), `Ui/HotkeyHandler.cs` (`Apply(setting, announce)`); the catalogs regenerated; tests `FakeAutostart`, `FakeKillSwitchState` and `FakeMeteredState` (which also record what's configured), `FakeTorrentService` (records options, goals and limits), `MainWindowFixture` (an applier per host, adapters), `WindowMessages.PostKeyDown`, `Gui.EndModalLater`.

#### Steps
- [x] Write `SettingsDialog` after wxKit's `samples/Settings/SettingsDialog.cs`:
  - A `Dialog` with a `Notebook` of four pages and a `StdDialogButtonSizer` with OK, Cancel and Apply. Escape cancels.
  - Each page reads from a copy of `AppSettings`, and writes back only on OK or Apply.
  - As built: each page is a `Panel` with `Check()` (a `FieldError` or null) and `WriteTo(section)`. OK and Apply check the pages in order; the first field that fails gets its tab chosen, a warning box naming the field and its range, then the focus, and nothing is applied. The dialog's `Apply` delegate is `SettingsApplier.ApplyAsync`, set by `MainWindow.ShowSettings(page)` (File, then Settings, Ctrl+,); what couldn't be applied is shown in one error box. OK and Apply ignore a second press while applying. The stock Apply button is "&Apply" on Windows, so no page uses A as a mnemonic. The dialog has its own `LiveRegion`.
- [x] **General page:**
  - Interface language: a choice listing "System" first, then native names from `LanguageList`.
  - Checkboxes: start with Windows, close to tray, ask where to save and which files, reserve disk space when adding, check for updates on startup.
  - Default download folder, with a Browse… button.
  - Show or hide Ondine from anywhere: `HotkeyField`, a read-only text field that records the key combination pressed in it (Backspace clears it, meaning none). It shows the combination in words through `Hotkey` (Task 15), "Ctrl+Alt+Shift+O", which screen readers read, and refuses a combination without Ctrl or Alt.
  - The list's columns aren't here: they're in View → Columns….
  - As built: the field takes keys in its own `CharHook`, which wxWidgets sends to the focused window before the dialog's navigation and mnemonics, so Alt+letter is recorded; Tab, Escape, Enter, the arrows, Home, End, the page keys, Insert and the modifiers alone go on, and so does Alt+F4. A key a combination could end in, pressed without Ctrl or Alt, is refused with "Press the key together with Ctrl or Alt."; each recorded key, and "None" after Backspace, is announced. Tests call `HandleKey`. A setting that isn't a key shows as None. A note under the field says how to change it. While the old key is registered, pressing that same key reaches Windows' hotkey, not the field.
  - As built: the close to tray check box became "&Close to the system tray" at the owner's request, with the same term in every catalog and glossary.
- [x] **Connection page:**
  - Port (0 = random), maximum connections, download and upload limits in KB/s (0 = unlimited).
  - Maximum active downloads and maximum active seeds (0 = no limit), with a note that the rest wait as Queued.
  - "Pause on metered networks" checkbox, with a note that a torrent can still be resumed by hand.
  - Seeding goal: "Keep seeding" (the default), "Stop at ratio" or "Stop after seeding for (hours)", as a choice, with a number field for the last two. A note under it says what reaching the goal does: the torrent stops seeding and shows as Paused.
  - Validation errors name the field and the allowed range.
  - As built: plain text fields, read in the interface language's number format (a point is taken for the ratio and hours too): port 0 to 65535, connections 1 to 10000, limits 0 to 1000000 KB/s, active downloads and seeds 0 to 1000, ratio 0.1 to 100, hours 1 to 10000. The seeding goal has two fields, "Stop at ratio" and "Stop after this many hours", each enabled, and checked, only while its goal is chosen; the other keeps its last value.
- [x] **VPN protection page:**
  - On/off checkbox.
  - An adapter choice listing name and description, with a "&Refresh" button.
  - Automatic resume checkbox.
  - The current state as read-only text.
  - A static note on TUN mode for proxy-based tools.
  - As built: the adapters come from `INetworkSource.GetAdapters` (a `Func` the main window gets from `Program`), loopback left out, each "Name (Description)" unless they're the same. An adapter chosen before that isn't there now is listed first as "Name (not connected)" and stays chosen. Turning protection on with no adapter chosen is refused. The state ("Off", "Protected by the VPN", "Blocked: …") and the adapters are read when the page opens and on Refresh, which announces "Refreshed, 3 adapters"; nothing changes under the user by itself.
  - As built after the manual review: the list had fifty-one adapters on the owner's machine. `KillSwitch/AdapterClassifier` (no wxKit) now decides: by default only likely VPNs (PPP, tunnel or virtual adapters, or a name or description with VPN, WireGuard, AmneziaWG, Wintun, TAP-Windows, OpenVPN, sing-box, Hiddify, v2ray, Xray, Outline, IKEv2, SSTP, L2TP or PPTP, or the word TAP or TUN), connected first, then the other connected adapters, each in Windows' order. Noise is hidden even when connected or VPN-like: names or descriptions ending in "-0000"-style numbers, WFP, LightWeight Filter, QoS Packet Scheduler, Native MAC Layer, Filter Driver, WAN Miniport, Teredo, ISATAP, 6to4, IP-HTTPS, Kernel Debug, Wi-Fi Direct, Bluetooth and Personal Area Network; Hyper-V's vEthernet shows only while connected. "Show a&ll adapters", a check box under the adapter row, off by default and not saved (it only changes what's listed), lists every adapter but loopback in the same order. The adapter chosen in Settings is always listed, wherever the rules would put it, and one that's gone still shows first as "(not connected)". Refresh and its announcement count what's listed. Tests: `AdapterClassifierTests` (a 54-entry laptop list with one "BlancVPN WireGuard" adapter, the VPN apps' adapters, the noise, Hyper-V, the chosen adapter, show all), and in `SettingsDialogTests` the check box's name, role and state, the default list, show all and back with the choice kept and Refresh's count, a hidden chosen adapter, show all not saved, and adapters that can't be read.
- [x] **Notifications page:** a checkbox for each event (download finished, VPN lost, VPN back, errors, paused for a metered network), whether toasts are shown, and whether Ondine's sounds play. A note says Windows also plays its own sound with each toast, and how to turn that off for Ondine (Windows Settings → System → Notifications → Ondine → "Play a sound when a notification arrives").
- [x] Write `SettingsApplier`, which on OK or Apply saves through `SettingsService` and then hands each change to the part that owns it:
  - **General:** `IAutostart`, the default folder, the ask-before-adding flag, close to tray (`TrayIcon.SetCloseToTray`), the hotkey (`IHotkeyRegistrar`), and the reserve-disk-space flag (through `ITorrentService.ApplyOptionsAsync`, never MonoTorrent directly).
  - **The language applies at once.** After OK or Apply with a new language, the Settings dialog closes, `InterfaceLanguage.Apply` runs, and `MainWindowHost` rebuilds the window: a new `MainWindow` is created at the old one's position and size, the list's sort, filter, focus and selection are restored by torrent Id, `TrayIcon.RebuildMenu()` runs, the host's `Current` switches to the new window, and only then is the old one disposed (which detaches its handlers, Task 11). Rebuilding is what flips the layout direction for Hebrew, since open windows keep theirs. `LiveRegion` then announces "Language changed" in the new language. There's no Language menu: the setting is one place, and changing the language is rare.
  - **Connection:** `ITorrentService.ApplyOptionsAsync` (port, connections, speed limits, via `SettingsMapper`), `SetSeedingGoal`, `SetRunLimits`, and the metered setting to `MeteredNetworkService`.
  - **VPN protection:** `KillSwitchService.Configure`.
  - **Notifications:** `NotificationFilter`, and the sound flag to `Notifier`.
  - As built: `ApplyAsync(edited)` saves the four pages over the settings in force (the view, and the first-run answer, stay as they are) and hands over only what changed, compared through `SettingsMapper`; a refusal (autostart, a key another program has, an exception from the engine, the kill switch or the metered watch) becomes a plain sentence in the result, and the rest is still applied. Notifications need nothing handed over: `Notifier` reads the settings, through `NotificationFilter`, for each event, the sounds included. The tray icon and the hotkey handler are properties `Program.StartBackground` sets (and clears on exit); the hotkey is applied without the main window's announcement, since the dialog shows the problem. The language: `ApplyAsync` reports it, the dialog closes (Apply too), and `MainWindow.ShowSettings` posts `ApplyLanguage(setting)`, which runs `InterfaceLanguage.Apply`, `MainWindowHost.Rebuild` (now restoring the selection as well as the focus, by Id, through `TorrentListView.Choose`; sort and filter come from the saved view), `TrayIcon.RebuildMenu`, raises the new window when the old one was shown, and announces "Language changed".
- [x] GUI tests:
  - Every input on every page has a label and an accessible name.
  - The tab names.
  - Escape cancels without saving.
  - Validation rejects an out-of-range port.
- [x] Write `FirstRunPrompt`. On the first start, a `MessageDialog` with `OK | Cancel` explains the kill switch in two sentences:
  - `SetOKCancelLabels` gives "&Set up VPN protection" and "&Not now".
  - OK opens Settings on its VPN protection page. Escape and the close button mean Not now.
  - The answer is recorded in settings.
  - As built: `MainWindow.OfferVpnProtection`, posted by `Program` once the window is shown (not when started minimized or in the tray, so it waits for a start the user sees); it sets `VpnSettings.FirstRunPromptShown` whatever the answer. Its text: "With VPN protection on, torrents connect only through your VPN, and stop the moment the VPN drops. Do you want to set it up now?"
- [x] tests for `SettingsApplier`, with fakes of `ITorrentService`, `IKillSwitchState` (and the kill switch's `Configure`), `IAutostart` and `IHotkeyRegistrar`: each page's change reaches its owner, engine options go only through `ApplyOptionsAsync`, the limits and metered setting arrive, and Cancel reaches none of them.
- [x] `LanguageRebuildTests` (GUI): switching to Hebrew rebuilds the main window right to left with the same torrent focused and the same filter; switching back to English restores left to right; after the rebuild, raising `TorrentFinished` on the fake service causes no unhandled exception, and `MainWindowHost.Current` is the new window.
- [x] tests for the hotkey field: recording a combination, Backspace clearing it, and a plain letter without modifiers refused.
- [x] tests for `FirstRunPrompt`: the labels, the id mapping, and the Cancel style, built without showing.
  - As built: `SettingsDialogTests` (tabs; every field, check box and button named after its label, the label made just before each field; mnemonics unique per page with the buttons; values shown and collected; the language list; each number's range and message; ratio and hours only for their goal; no adapter refused; loopback left out and a missing adapter kept; Refresh; Apply shows problems; a new language reported; a real Escape, posted through the message loop to the focused field, closes it with Cancel and nothing saved or handed over), `SettingsApplierTests` (15: nothing changed, saved with the view kept, autostart and its refusal, close to tray on a real tray icon, the hotkey and a taken one, reserve disk space and the connection page only through `ApplyOptionsAsync`, goal, limits and metered, the kill switch, a new language reported and not yet applied, the first-run answer kept, an engine refusal, Cancel in the dialog reaching none), `LanguageRebuildTests` (Hebrew and back, focus, selection and filter kept, no handlers left, `TorrentFinished` from a thread-pool thread after a rebuild, and the whole path through the dialog's Apply), `HotkeyFieldTests`, `FirstRunPromptTests` (also the main window: Set up opens the VPN page, Not now asks once). Tests that wait for a modal dialog to close end it themselves after three seconds (`Gui.EndModalLater`), so a failure doesn't hang the run. Mutation checks: restoring only the focus fails the selection check; leaving the applier off the dialog fails the Apply-path test. English and Hebrew screenshots of the four pages and a layout check (nothing outside its page, no overlaps, no clipped label) looked at through a scratch test, not committed: nothing found. JAWS reading of the dialog, the hotkey field with real keys, and the task dialog (skipped: not automatable); ondine.exe not run, since it would register the real hotkey.

### Task 17: Coverage tests for every window: mnemonics, labels, right-to-left, layout and screenshots

#### Files
- Create: `tests/Ondine.Tests/Ui/WindowCatalog.cs`, `tests/Ondine.Tests/Ui/MnemonicTests.cs`, `tests/Ondine.Tests/Ui/LabelTests.cs`, `tests/Ondine.Tests/Ui/TextDirectionTests.cs`
- Create: `tests/Ondine.Tests/Ui/LayoutTests.cs`, `tests/Ondine.Tests/Ui/LayoutInspector.cs`, `tests/Ondine.Tests/Ui/LayoutProblem.cs`, `tests/Ondine.Tests/Ui/ScreenshotTests.cs`
- Modify: `.gitignore` (`artifacts/`), `CLAUDE.md`
- As built: also `WindowEntry.cs` (one catalog entry: name, type, builder), `WindowTree.cs` (the visible controls, a notebook's chosen tab only, live regions left out; captions, stock buttons, how a control is named in a message) and `WindowCapture.cs` (the screenshot itself); `.gitignore` needed no change, since the Visual Studio template's `artifacts/` line already ignores the folder; `src/Ondine/locale/de/Ondine.po` and `fr/Ondine.po` (three entries translated, see `MnemonicTests`).

#### Steps
- [x] Write `WindowCatalog`, a hand-written list that builds every Ondine `Frame` and `Dialog` subclass, with fakes of the engine-side interfaces: `MainWindow`, `AddTorrentDialog`, `DetailsDialog`, `SettingsDialog` (each of its pages), `ColumnsDialog`. Task 20 adds `UpdateDialog`.
  - A reflection test compares it with every non-abstract `Frame` and `Dialog` subclass in the Ondine assembly, and fails when one is missing, as PlanCake's `MnemonicTests` does.
  - The message dialogs built by `RemoveConfirmation` and `FirstRunPrompt`, and the native About box, aren't subclasses; their own tests (Tasks 13, 16 and 11) check their text.
  - As built: 11 entries, each tab its own (`MainWindow` with five sample torrents, `AddTorrentDialog` for a torrent file and for a magnet link, `DetailsDialog-General`/`-Files`/`-Peers`, `SettingsDialog-General`/`-Connection`/`-Vpn`/`-Notifications`, `ColumnsDialog`), over `MainWindowFixture`'s fakes with a hidden parent frame. `WindowCatalog.Run(name, language, show, body)` puts the language in force inside an `InterfaceLanguageScope` (checking the catalog loaded), builds the window, shows it when asked, and destroys everything afterwards. The reflection test and a second one, that every tab of every window with tabs has an entry, are in `MnemonicTests`.
- [x] `MnemonicTests`, in every language in `LanguageList`:
  - No duplicate `&` letter in any menu level, or among the labels, buttons and checkboxes of one window or page.
  - Every button and checkbox has a mnemonic. The exception is stock buttons (`StandardId` Ok, Cancel, Apply and Close), whose labels come from wxWidgets.
  - As built: every menu level of the main window (the context menu included) and the tray menu, every item with a mnemonic of its own; each catalog window's visible labels, buttons, check boxes and group boxes (stock buttons included in the uniqueness check, since Apply has one). It found three real collisions, fixed in the catalogs: German's stock "Ü&bernehmen" against the untranslated "&Browse..." (General) and "The VPN connection is &back" (Notifications), now "&Durchsuchen..." and "Die VPN-Verbindung ist &wieder da"; and in French "&Size:", untranslated in Ondine's catalog but translated by wxWidgets' own as "&Taille :" (`_` looks in every loaded catalog), against "&Trackers:" in Details, now "Tai&lle :".
- [x] `LabelTests`: every text field, choice, spin control and list in every window has a non-empty accessible name.
- [x] `TextDirectionTests`: in Hebrew every window's `LayoutDirection` is right to left, and in English left to right.
- [x] Write `LayoutInspector`, which walks a shown window's visible `Children` recursively and reports `LayoutProblem`s:
  - Two visible siblings whose `Rect`s overlap (beyond a 1-pixel border tolerance).
  - A control that reaches outside its parent's `ClientRect`.
  - A label, button or checkbox narrower or shorter than its `BestSize`, which means its text is clipped.
  - A control of zero width or height.
  - As built: live regions are left out (empty labels outside every sizer), and a frame's status bar may sit below the client area, where wxWidgets puts it. A test places controls by hand, wrongly, and checks that each of the four problems is found and named.
- [x] `LayoutTests`: every window in `WindowCatalog`, shown at its initial size, has no `LayoutProblem`, in English, in German (the longest strings) and in Hebrew. A failure names the window, the control (its label or accessible name) and the problem.
  - As built: every window passed in all three languages on the first run, so no window needed a fix.
- [x] `ScreenshotTests`, marked `[Trait("Category", "Screenshots")]`, which the test validation command and CI leave out with `--filter-not-trait "Category=Screenshots"`: each window in `WindowCatalog`, shown, is captured to `artifacts/screenshots/<language>/<Window>.png` in English and Hebrew. The run is `dotnet test --project tests/Ondine.Tests -- --filter-trait "Category=Screenshots"`. After any task that adds or changes a window, the agent runs it and looks at the images: alignment, spacing, nothing crowded or cut off.
  - As built: `WindowCapture` has Windows draw the window itself (`PrintWindow` with `PW_RENDERFULLCONTENT` into a 32-bit DIB), crops the invisible resize borders (`DWMWA_EXTENDED_FRAME_BOUNDS`), turns a right-to-left window's picture back (it comes out mirrored), and hands it to wxKit as a BMP to save as PNG. wxKit 0.1.1 has `Image.AddPngHandler()`, which `Bitmap.SaveFile` lacked before; the capture checks `Image.ImageExtensionWildcard` lists PNG before saving, so a missing handler fails the test instead of waiting on wxWidgets' message box. A `WindowDC` + `Blit` copy, the plan's first idea, took other windows on the screen into the picture and left text transparent. Looked at all 22: every window lays out cleanly in both languages; in Hebrew, English strings not translated yet show bidi reordering ("torrents 5", "KB/s 62.5", a full stop at the start), which Task 18's translations remove. The main window's columns other than Name fit their headings only (Task 11's design), so values such as Downloading, 5.76 GB or 12 of 340 are cut short with an ellipsis while the list has room to spare.
- [x] Add both to `CLAUDE.md`: the layout rules, the screenshot command, and that screenshots are looked at before a UI change is finished.
- [x] All of these run in the GUI harness.

### Task 18: Translate the interface

#### Files
- Modify: `src/Ondine/locale/Ondine.pot`, `src/Ondine/locale/{ru,uk,fr,he,de}/Ondine.po`
- Modify: `tests/Ondine.Tests/Localization/CatalogLoadingTests.cs`
- As built: also `docs/glossaries/{ru,uk,fr,de,he}.json`, `tests/Ondine.Tests/Localization/TranslationCatalogTests.cs` and `InterfaceLanguageScope.cs`, `tests/Ondine.Tests/Ui/WindowCatalog.cs`, `CLAUDE.md`.

#### Steps
- [x] Regenerate the template with `dotnet build -t:WxKitExtract` and merge it into every catalog with `-t:WxKitUpdateCatalogs`.
  - As built: only source references had moved; no string changed.
- [x] Translate Russian, Ukrainian (with «папка», never «тека»), French, Hebrew and German in full:
  - Keep `{0}` placeholders and `\t` shortcuts.
  - Choose mnemonics that don't collide.
  - Use the plural forms from each catalog's header.
  - As built: all 303 entries in every catalog. Shortcuts keep their English key names (`Ctrl+O`, `Delete`) in every language, German included, as the hotkey field writes them. The status words are nouns or adjectives, since the same entries name the View, Show filters ("Torrents: Seeding"). Names go after a colon or a dash where a case ending would otherwise be needed (Russian «Приостановлено: {0}», German "Pausiert: {0}"). Hebrew sizes and speeds keep KB, MB and KB/s in Latin letters with a left-to-right mark before the number, so they read "5.76 GB" and not "GB 5.76" in a right-to-left list; Hebrew mnemonics are Hebrew letters, as in PlanCake's Hebrew catalog. Quoted status names keep their words together with non-breaking spaces; French takes a non-breaking space before a colon and inside « », and a narrow one before ? ! ;. The stock buttons' own wxWidgets labels were checked in every catalog (Apply is "&Применить", "&Застосувати", "&Appliquer" and "Ü&bernehmen"; OK, Cancel and Close have no mnemonic on Windows), and no label shares a letter with them. Because wxKit 0.1.1's `_()` looks in every loaded catalog, wxWidgets' stock Cancel button now reads "ביטול" in Hebrew from Ondine's own "Cancel" entry, while OK and Apply stay English there.
- [x] Write a glossary at `docs/glossaries/<code>.json` (outside `help/`, so the installer doesn't ship it) for the fixed terms (torrent, seed, peer, magnet link, kill switch, adapter, queued, metered network, Blocked by VPN), for the manual to use later.
  - As built: PlanCake's glossary format (language, names, direction, never-translate rules, terms with context and notes), with every status word, the units, and Windows' own names for metered connections and network adapters, and the owner's term for the system tray.
- [x] Turn on the translated-string check in `CatalogLoadingTests` (a known menu string comes back in German).
  - As built: every translated language returns a translated menu string with its shortcut kept; German returns "&Datei" and "Torrent-Datei &öffnen...\tCtrl+O"; Russian picks each of its three plural forms (1, 3, 5, 11, 21, 22). `Catalog_HasNoEmptyTranslations` is on. `WindowCatalog` now hands the engine's text to the catalogs as `Program` does, so sizes in the window tests and screenshots are in the language too.
- [x] `Check-Catalogs.ps1`, `MnemonicTests` and the build pass with no WXKIT warnings.
  - As built: `MnemonicTests` found one collision on the first run (Russian Sort by: «Пи&ры» against «&Размер»), fixed as «Пир&ы». `LayoutTests` pass in English, German and Hebrew; screenshots of every window in English, Hebrew, German, Russian, Ukrainian and French were looked at (the last four through a temporary change to `ScreenshotTests`): nothing clipped or overflowing.

### Task 19: Installer, file associations and the toast shortcut

#### Files
- Create: `installer/ondine.iss`, `installer/Build-Installer.ps1`, `installer/signing.example.json`, `installer/deploy.example.json`, `installer/CodeDependencies.iss`
- Create: `installer/Languages/Custom.{en,ru,uk,fr,he,de}.isl`
- Create: `tests/Ondine.Tests/InstallerTests.cs`
- Modify: `.gitignore` (`installer/signing.json`, `installer/deploy.json`, `installer/Output/`, if PlanCake's doesn't already cover them)
- As built: `.gitignore` already had all three (Task 1). Also `src/Ondine/Ondine.csproj` and `THIRD-PARTY-NOTICES.txt`.

#### Steps
- [x] Adapt PlanCake's installer files:
  - A new permanent `AppId`; `DefaultDirName={autopf}\Oire\Ondine`.
  - Dependencies: only the base **.NET 10 Runtime**. The app doesn't use WinForms or WPF, so it needs neither the Desktop Runtime nor WebView2.
  - `Build-Installer.ps1` without PlanCake's `Compile-Translations.ps1` step, since the build embeds the catalogs, and without the portable zip. PlanCake's `build-installer.bat` wrapper isn't copied: the script runs from PowerShell, and the repository stays LF-only.
  - The `[Files]` list matching `$ShippedItems` in `Build-Installer.ps1`, including wxKit's native libraries next to the exe, `sounds\` and `THIRD-PARTY-NOTICES.txt`. Task 21 adds `help\`.
  - The uninstaller removes the `HKCU\Software\Microsoft\Windows\CurrentVersion\Run` value `Ondine` that `AutostartService` writes (`[UninstallDelete]` can't reach the registry, so `[Registry]` with `Flags: uninsdeletevalue dontcreatekey`).
  - Signing through the same Azure setup. The `-Appcast` and `-Deploy` switches come in Task 20.
  - As built: the app publishes as one file, as PlanCake does (`PublishSingleFile` in `Ondine.csproj`, framework-dependent), so what ships is `ondine.exe`, `wxkitnative.dll` (the only native library wxKit 0.1.1 brings), `sounds\`, `LICENSE.txt` and `THIRD-PARTY-NOTICES.txt`. `LICENSE.txt` is new: the notices point to it, and Apache 2.0 asks for the license to go with the program; the `.csproj` copies the repository's `LICENSE` under that name, as PlanCake's does. The publish output is `src/Ondine/bin/Release/publish`. `Build-Installer.ps1` also stops when the publish folder holds an item that is neither in `$ShippedItems` nor in `$UnshippedItems` (only `ondine.pdb`), so a new native library after a wxKit update can't be left out silently. The installer is for everyone (`PrivilegesRequired=admin`, as PlanCake's), and its paths and registry keys use `{autopf}`, `{autoprograms}` and `HKA`, so a per-user install would also be right. `MinVersion` is 10.0.19041, the target framework's. Ondine has no icon yet, so the wizard keeps Inno Setup's. As PlanCake's does, the uninstaller asks (default No, silent means No) whether to delete the data folder; the downloaded files are never touched. Nothing is signed here: without `signing.json` the script warns and builds unsigned.
- [x] Create the Start-menu shortcut in `[Icons]` at `{autoprograms}\Oire\Ondine`, which matches `App.ToastShortcutPath`, with `AppUserModelID: "Oire.Ondine"`, which matches `App.AppUserModelId`.
  - As built: there is no program group; this is the one Start-menu shortcut, plus an optional desktop one (unchecked task).
- [x] Register file associations in `[Registry]`, after PlanCake's pattern:
  - The ProgID `Ondine.Torrent` (open verb `"{app}\ondine.exe" "%1"`), listed in `.torrent` `OpenWithProgids`.
  - A `magnet` URL protocol (`URL Protocol` value, the same open command).
  - `Capabilities` with `FileAssociations` and `URLAssociations`, and `RegisteredApplications`.
  - Never take over the default silently; the user picks Ondine in Windows' Default apps.
  - As built: magnet links get their own ProgID, `Ondine.Magnet` (a URL type with `URL Protocol` and the open command), which `URLAssociations` names. The `magnet` key itself is written only when no program handles magnet links yet or Ondine already does (`MagnetSchemeIsFree`, decided once from HKCR); writing it over another client's command would take magnet links away from that client. It carries no uninstall flag: `RemoveMagnetScheme` deletes it on uninstall only while its command is still Ondine's. Also an `Applications\ondine.exe` entry with `SupportedTypes` `.torrent`, as PlanCake has. The extension's default value is never written.
- [x] Write `Custom.<code>.isl` for all six languages, each with every key of `Custom.en.isl`, saved as UTF-8 with a BOM.
  - As built: `AppDescription` (the About box's tagline without its period, also the shortcut's comment and the Default apps description), `TorrentFileType`, `MagnetLinkType` and `RemoveUserData`, in the glossaries' terms. Inno Setup 6 ships Russian, Ukrainian, French, Hebrew and German message files, so `[Languages]` follows PlanCake's lines exactly.
- [x] `InstallerTests`, after PlanCake's:
  - Every `.isl` has all keys and a BOM.
  - Every language has a `[Languages]` line.
  - `[Files]` matches `$ShippedItems`.
  - The `[Icons]` shortcut path and `AppUserModelID` equal `App.ToastShortcutPath` and `App.AppUserModelId`.
  - As built: 43 tests, also: no empty message, the `.isl` set equals `LanguageList.SupportedCodes`, the script's BOM, the publish folder the script and the `.iss` share, the exe name, the install folder, the Run value line (HKCU, `ValueType: none`, `AutostartService.ValueName`), `RegisteredApplications` and both capabilities, `OpenWithProgids`, no value on the `.torrent` key, every `magnet` key line under `Check: MagnetSchemeIsFree` with no uninstall flag, only the open verb, the quoted `"%1"` in all four open commands, and `Dependency_AddDotNet100` as the only dependency. `Build-Installer.ps1` built `ondine-v1.0.0.32-setup.exe` (unsigned, about 9.6 MB) with no ISCC warnings; the installer was not run (it would write the real registry and Start menu).

### Task 20: Automatic updates

#### Files
- Create: `src/Ondine/Services/UpdateService.cs`, `src/Ondine/Services/UpdateInfo.cs`, `src/Ondine/Ui/UpdateDialog.cs`
- Modify: `src/Ondine/Ondine.csproj`, `src/Ondine/Utils/Constants/App.cs`, `src/Ondine/Ui/MainWindow.cs`, `src/Ondine/Program.cs`, `installer/Build-Installer.ps1`, `.gitignore` (`keys/`, `installer/deploy.json`), `THIRD-PARTY-NOTICES.txt`, `tests/Ondine.Tests/Ui/WindowCatalog.cs`
- Create: `tests/Ondine.Tests/Services/UpdateServiceTests.cs`, `tests/Ondine.Tests/Ui/UpdateDialogTests.cs`
- As built: `.gitignore` already had `keys/` and `installer/deploy.json` (Task 1), so it's unchanged. Also created `Services/IUpdateService.cs`, `IUpdateReporter.cs`, `UpdateVersionAccessor.cs`, `SparkleLogWriter.cs`, `ReleaseNotesFormatter.cs`, `Ui/UpdateReporter.cs`, the five catalogs and the template, `CLAUDE.md` (an Updates section), and the tests `Services/{LocalAppcast,FakeUpdateReporter,SynchronousProgress,ReleaseNotesFormatterTests}.cs`, `Ui/{FakeUpdateService,MainWindowUpdateTests}.cs`, `InstallerTests.cs` (three release-script tests), `Ui/MainWindowFixture.cs`.

#### Steps
- [x] Add `NetSparkleUpdater.SparkleUpdater` (the core package only, not a UI package), pinned, with its `THIRD-PARTY-NOTICES.txt` entry. Generate a **development** Ed25519 key pair with `netsparkle-generate-appcast --generate-keys --key-path keys` (gitignored), and put its public key in `App.UpdatePublicKey` with a comment saying it's the development key. The real signing key is made once at release setup (Post-completion), backed up, and its public key replaces this one before the first release.
  - As built: pinned to `3.1.0`, PlanCake's version (the NetSparkle source read is master, versioned 3.1.0-preview, January 2026). The notices name it and `NetSparkleUpdater.Chaos.NaCl`, which it brings. The single-file publish bundles both into `ondine.exe`, so the shipped set is unchanged. The appcast generator is a global dotnet tool (`NetSparkleUpdater.Tools.AppCastGenerator`, 2.9.0 here), as PlanCake has it.
- [x] Write `UpdateService` over NetSparkle's `SparkleUpdater` with no UI factory and signature verification required:
  - `CheckAsync(bool userAsked)` returns an `UpdateInfo` (version, release notes as plain text, size) or none.
  - `DownloadAndInstallAsync(UpdateInfo, IProgress<double>, CancellationToken)` downloads the installer, which NetSparkle verifies against the Ed25519 signature, then starts it and closes Ondine through the normal exit path (save `torrents.json`, stop and dispose the engine, the tray and the hotkey), never by killing the process.
  - A failed check is logged; when the user asked, it's also shown.
  - As built: `SecurityMode.Strict` with the key in `App.UpdatePublicKey`; a key that isn't base64 of 32 bytes turns checks off (logged), as in PlanCake. NetSparkle's configuration is its in-memory `DefaultConfiguration` with `UpdateVersionAccessor` (the About box's version), so nothing goes to the registry and skipped versions don't exist. Checks run one at a time. "Up to date" and a failed check reach the user through `IUpdateReporter` (`Ui/UpdateReporter` posts to the current main window), only when the user asked. Release notes are the appcast item's embedded description (the Markdown the release script embeds), turned into plain text by `ReleaseNotesFormatter` (Markdown or HTML). Installers download to `%TEMP%\Oire\Ondine` as `ondine-update-<guid>.exe`; earlier ones are deleted first, and one that fails its signature is deleted. Installing is NetSparkle's: it checks the signature again, writes a script to `%TEMP%` that waits for Ondine's process to end (up to 90 seconds), then runs the installer, interactive. `DownloadAndInstallAsync` returns true once that script has started, and the main window then calls `Exit()`, the same path as File, then Exit, so Ondine closes normally; a script not started is deleted. `InstallerStarting` is the test seam.
- [x] Write `UpdateDialog`: the new version, the release notes in a read-only multi-line text field with a label, "&Install now", "&Later" and, while downloading, a labeled progress gauge with its percentage announced every 25 %. Escape means Later.
  - As built: title "Update available"; "Ondine X is available. You have version Y." and the download size; the notes field has the focus. Both buttons have ids of their own (so the mnemonic checks cover them), placed by the `StdDialogButtonSizer` as affirmative and cancel; Install now is the default. `EscapeId` is Later's id, so Escape and the close box press Later, which cancels a download under way and ends the dialog with Later's id. While downloading, "Download progress:" and the gauge show, Install now is off, "Downloading the update" is announced, then "25% downloaded" and so on. A failure shows an error box, then Install now again.
- [x] Wire it:
  - On startup, when "Check for updates on startup" is on, a quiet check 10 seconds after the window opens; it shows the dialog only when there's an update.
  - Help → Check for updates always shows a result: the dialog, or "Ondine is up to date" through `LiveRegion` and a message.
  - As built: the quiet check runs 10 seconds after `Application.Run` starts (`Program.UpdateCheckDelay`). An update it finds while the window is hidden in the tray, minimized or showing another dialog of Ondine's waits (`MainWindow.PendingUpdate`) until the window is activated or that dialog closes; every modal dialog of the main window now goes through one counting helper. "Ondine is up to date." is a message box, then the same words through `LiveRegion`; a failed check is an error box.
- [x] Extend `Build-Installer.ps1` with PlanCake's `-Appcast` (a signed appcast for `https://ondine.oire.dev/appcast.xml`, after Authenticode signing, since the Ed25519 signature covers the signed installer's bytes) and `-Deploy` (SCP to the host in `installer/deploy.json`, from `deploy.example.json`). Release notes per version in `changelogs/<version>.md`.
  - As built: as PlanCake's, plus a refusal when `keys/NetSparkle_Ed25519.pub` isn't `App.UpdatePublicKey`; `-Appcast` refuses to go out unsigned without `-NoSign`, and warns when HEAD lacks the `vX.Y.Z.N` tag. `-Deploy` uploads the installer, then the signature, then `appcast.xml`. `changelogs/` doesn't exist yet (Task 22 writes the first file); `-ChangeLog` names another folder. A trial run, `-Appcast -NoSign -AllowDirty` with the development key and a changelog in a temporary folder, wrote `appcast.xml` and its signature for `ondine-v1.0.0.33-setup.exe`; the generator's `--verify` accepted both signatures, and `UpdateService` with `App.UpdatePublicKey` read that appcast as offering 1.0.0.33 with its notes as plain text. `-Deploy` was not run.
- [x] Add `UpdateDialog` to `WindowCatalog`, so the mnemonic, label, layout and screenshot checks cover it.
  - As built: two entries, `UpdateDialog` and `UpdateDialog-Downloading` (40 % there). The English and Hebrew screenshots of both were looked at: nothing clipped or overlapping; in Hebrew the English sample notes are laid out right to left, their dashes at the line ends.
- [x] Enable Help → Check for updates.
- [x] tests for `UpdateService`, with a local appcast file and a fake installer: an update found, none (and "Ondine is up to date" shown only when the user asked), a bad signature refused, and a failed check reported only when the user asked.
  - As built: `LocalAppcast` signs an appcast and a fake installer with a key pair made for each test (Chaos.NaCl) and reads them as local files; NetSparkle's script is read, then swapped for `cmd /c exit 0` before it starts. 33 tests: found (asked or not), none (same version and older, asked or not), a bad appcast signature, another key, an unreadable appcast, a key that isn't one, a good download (bytes, progress, the script naming the download and Ondine's process id), a bad installer signature (nothing started, the file deleted), canceled, a script not started (deleted), old downloads deleted, the key format, `ToUpdateInfo`, the download folder, NetSparkle's log messages. Mutation: with `SecurityMode.Unsafe` the five signature tests fail. Also `ReleaseNotesFormatterTests` (7).
- [x] GUI tests for `UpdateDialog`: the labels, the notes field's name, and Escape mapping to Later.
  - As built: `UpdateDialogTests` (23: title and message, size, the notes field read-only and named by its label, no notes, buttons and their names, `EscapeId`, a real Escape posted to the focused field ending the dialog with Later's id, the gauge hidden then shown and named by its label, announcements at 25/75/100, `NextAnnouncement`, Install now, a failure, an exception, Later canceling a download) and `MainWindowUpdateTests` (12: the menu item through `WM_COMMAND`, the dialog on an update, none, the quiet check now or after the open dialog or kept while hidden, exiting through the normal path once the installer started, Later, up to date, failure, the reporter from another thread). JAWS reading of the dialog and its progress (skipped: not automatable).

### Task 21: The user manual and Help → User manual

#### Files
- Create: `src/Ondine/Services/ManualLocator.cs`, `src/Ondine/help/<code>/manual.html` (six languages)
- Modify: `src/Ondine/Ui/MainWindow.cs`, `src/Ondine/Ondine.csproj` (copy `help/` to the output), `installer/ondine.iss`, `installer/Build-Installer.ps1`
- Create: `tests/Ondine.Tests/Services/ManualLocatorTests.cs`
- As built: also `src/Ondine/Utils/InterfaceLanguage.cs` (`Current`), `installer/Languages/Custom.<code>.isl` (`ManualShortcut`), the five catalogs and the template, and the tests `Ui/MainWindowManualTests.cs`, `InstallerTests.cs`, `Localization/CatalogLoadingTests.cs`, `Localization/InterfaceLanguageScope.cs`, `Ui/WindowMessages.cs` (F1).

#### Steps
- [x] Write `ManualLocator.Find(appFolder, languageCode)`: `help\<code>\manual.html` for the resolved interface language (the two-letter code `InterfaceLanguage` actually applied, never "System"), then English.
  - As built: `InterfaceLanguage.Current` holds the code `Apply` last returned (English until then), so for "System" it's the language the loaded catalog names. `ManualLocator` takes the code through `LanguageList.Resolve`, so "System", an unknown code or a path can't name a folder: they find only the English manual; `fr-CA` counts as `fr`. `Candidates` lists the paths without repeats.
- [x] Help → User manual (F1) opens it in the default browser through `Desktop.Open`, and the menu item is enabled; a missing manual shows an error.
  - As built: F1 is the menu item's own accelerator (`User &manual\tF1`), so it works from anywhere in the main window. `MainWindow.OpenManual` (`Desktop.Open`) and `AppFolder` (`AppContext.BaseDirectory`) are the test seams. A missing manual says "Can't find the user manual. Reinstall Ondine to get it back.", and one Windows can't open "Can't open the user manual.", both error boxes, translated in every catalog. `AddItem` lost its `enabled` parameter, which only this item used.
- [x] **Main session step:** the manual is written with the `write-manual` skill, which a task agent can't run. The task agent finishes the rest of this task with a one-page placeholder `manual.html` per language, then stops and reports that the main session must run the skill. The main session writes the manual in all six languages, using the glossaries from Task 18. It covers adding torrents (Ctrl+V included, which has no menu item), the list and its keys, Details, Settings, the kill switch with the VPN list, TUN mode, the DNS caveat and PPTP's weakness, reserving disk space, sounds and turning off Windows' own toast sound, the global hotkey, updates, and forwarding a port in the router by hand.
  - The manual covers the queue limits, pausing on metered networks, and the View → Show filter too.
  - As built (the task agent's part): a one-page placeholder `src/Ondine/help/<code>/manual.html` per language (`lang`, `dir="rtl"` for Hebrew, a title, one heading, one sentence saying the manual is being written). The main session's step is still to do.
  - As built (the main session's part): the manual was written with the `write-manual` pipeline in English, then Russian, Ukrainian, French, Hebrew and German. The terms are in `docs/glossaries` (`base.json` holds the names that are never translated, and each language's file the rest). The owner reviewed the English manual and asked for interface changes along the way: the Show box and the Add torrent file button, Ctrl+Shift+P (pause or resume everything), the filtered adapter list, the keyboard on the tray icon, and the "system tray" wording. Those were committed separately.
- [x] The installer ships `help\`: add it to `[Files]` and to `$ShippedItems` in `Build-Installer.ps1` together, and add a Start-menu shortcut to the English or interface-language manual.
  - As built: `Ondine.csproj` copies `help\**` to the output and leaves it out of the single-file bundle, so the publish folder has `help\<code>\manual.html` as loose files. `Build-Installer.ps1` also stops when a language folder of `src/Ondine/help` has no `manual.html` in the publish output. The shortcut is `{autoprograms}\Oire\{cm:ManualShortcut}` ("Ondine User Manual" and its translations, the placeholders' titles), beside Ondine's own, opening `{app}\help\{language}\manual.html`: Setup's language, since the [Languages] names are the help folders' codes. It has no AppUserModelID, so the toast shortcut is untouched. `Build-Installer.ps1 -AllowDirty` built `ondine-v1.0.0.34-setup.exe` (unsigned) with all six manuals in it and no ISCC warnings; the installer was not run.
- [x] tests for `ManualLocator`: a language with a manual, the English fallback, and a missing manual. `InstallerTests` still match `[Files]` and `$ShippedItems`.
  - As built: `ManualLocatorTests` (25: the interface language, the English fallback, none, no help folder, real files, the candidates for Hebrew, English, `fr-CA`, and for "System", empty, null, an unknown code and a path; each language's manual in the output and an accessible page: doctype, `lang`, `dir`, a title, one `h1`). `MainWindowManualTests` (6: the item enabled and chosen through `WM_COMMAND` opening the French manual, F1 posted through the message loop, the English fallback, a missing manual, one Windows can't open, the default folder). `InstallerTests`: `help` shipped, the `[Files]` line, the manual shortcut (path, target, no AppUserModelID), a manual for every Setup language, the build script's check. `CatalogLoadingTests`: `Current` after `Apply`, "System" included.

### Task 22: Update documentation

#### Files
- Modify: `README.md`, `CLAUDE.md`, `CHANGELOG.md`
- Create: `docs/leak-testing.md`
- As built: also `changelogs/1.0.0.md` and this plan.

#### Steps
- [x] README:
  - What Ondine is and isn't.
  - Installing, and making Ondine the handler for `.torrent` and `magnet:` in Default apps.
  - The kill switch in plain words:
    - Which VPNs work, and TUN mode for proxy-based tools.
    - That Resume waits while the VPN is down.
    - The DNS caveat, and that PPTP is cryptographically broken.
  - Incoming connections: Ondine never opens router ports itself (no UPnP or NAT-PMP). Users without a VPN can forward the port in their router by hand and set it in Settings; with a VPN, use the provider's port forwarding where it exists.
  - Keyboard shortcuts.
  - Active-torrent limits, pausing on metered networks, and the View → Show filter.
  - Building from source, including gettext.
  - License.
  - As built: the short README extended with sections in this order: what Ondine is not, installing (requirements, the Start-menu shortcuts, the languages, the manual) with Default apps on Windows 11 and 10, adding and following torrents, the kill switch (which VPNs, TUN mode, turning it on with the filtered adapter list, when the VPN drops, DNS and PPTP), incoming connections, the queue, metered networks and the Show filter, keyboard shortcuts as a list (the menu shortcuts, Ctrl+V, Ctrl+Shift+P, Enter, Shift+F10 or the Applications key, F5 in Details, Ctrl+Alt+Shift+O, the tray icon's keys), reporting a problem (the issues page and the logs), building from source (the catalog check, gettext, the installer with `-AllowDirty`), and the license with the third-party notices. Headings, short paragraphs and lists only; the wording follows the manual's.
- [x] `CLAUDE.md`:
  - The layering rule: `Ui/` vs `Engine/` and `KillSwitch/`, and `Engine/` options mapped from `AppSettings`.
  - The threading rule: `Application.Post` in every `Ui/` handler of an engine or kill switch event.
  - Kill switch rules:
    - Stop first, and fail closed.
    - Every new socket path goes through `Engine/Binding`, and addresses are decided at call time.
    - Swap the HTTP handler on every rebind.
    - Task 3's tests must stay.
  - The wxKit gotchas from this plan's Context: no `GetItemData`/`SortItems`, message dialogs instead of task dialogs, the GUI-thread rule, the translation domain, the toast shortcut that wxWidgets creates when it's missing, no hotkey event, and no sound class.
  - The MonoTorrent pin and what to check when moving it: the settings API, `DhtEndPoint`, the UDP tracker copy, and the `TorrentState` test.
  - Localization rules, and rebuilding the main window on a language change.
  - Releasing: the installer, the appcast and deploy, and the changelogs.
  - Its size: if it's over about 40,000 characters, move areas into `docs/architecture/` as Task 1 describes.
  - As built: the layering, threading, localization and most wxKit rules were already there from earlier tasks, so only what was missing was added. The kill switch section gained `StopForBlockAsync` setting Blocked first, the HTTP handler swap on every `BindAddress` change, the HTTP tracker creators and the UDP tracker copy, and "Task 3's tests stay" (`BindingTests`, plus the leak test). The list's line now says how `TorrentListView` handles Enter, Space and double-click (`RowOpened`). Dependencies lists what to check when moving MonoTorrent: the settings API and `DhtEndPoint`, the UDP tracker copy and the HTTP tracker creators, the two stop races in `StopLockedAsync`, `FileCreatingPieceWriter`, then `BindingTests`, `StatusMapperTests`, the loopback download tests and the leak test. A new Releasing section after PlanCake's: the one-time production update key, catalogs and manuals, the changelogs, `Build-Installer.ps1 -Appcast`/`-Deploy`, the four-part tag, the GitHub release, the next cycle's tag. Structure names what `docs/` holds. 26,552 characters, so nothing moved to `docs/architecture/`.
- [x] `docs/leak-testing.md`, the manual release check:
  - **Capture:** `pktmon` on the physical adapter, filtered to Ondine's port, plus ipleak.net's torrent detection magnet link.
  - **VPNs:** WireGuard, OpenVPN, a Windows built-in VPN (IKEv2 or SSTP, plus PPTP), AmneziaWG, and sing-box or v2rayN in TUN mode.
  - **Cases:**
    - Disconnecting mid-download, and reconnecting with a new IP.
    - Sleep and wake, and switching Wi-Fi.
    - Starting before the VPN, and adding a magnet link before it connects (nothing may listen or send).
    - Turning the switch on while downloading.
  - **Passing:** no BitTorrent packets on the physical adapter, and ipleak.net never shows the real IP.
  - As built: written as steps. Preparing sets a fixed incoming port (with 0 the listener and the DHT get random ports a filter can't name), finds the physical adapter's `pktmon` id (`pktmon list`, matched against `Get-NetAdapter -Physical`) and sets the filter (`pktmon filter remove`, `pktmon filter add Ondine -p 51413`). Three checks per case: the capture (`pktmon start --capture --comp <id> --file-name`, `pktmon stop`, `pktmon etl2txt`, a `PktGroupId` count, `pktmon etl2pcap` for Wireshark); Ondine's sockets (`Get-NetTCPConnection` and `Get-NetUDPEndpoint -OwningProcess`, against the VPN adapter's addresses), added because outgoing peer and tracker connections use other local ports than the one the filter names; and ipleak.net's torrent detection. Six cases (the plan's, with reconnecting also tried with automatic resume off), the passing rules, an optional Wireshark look (port 6771 for local peer discovery), and what to record. DNS lookups aren't bound: a DNS query on the physical adapter is recorded with the VPN's name, not counted as a failure.
- [x] `CHANGELOG.md`: an Unreleased entry listing v1's features, and `changelogs/<version>.md` for the appcast when the version is set.
  - As built: the Unreleased entry follows PlanCake's format (a short introduction, then Added with bold leads in plain words), and the header says where the update dialog's notes come from. No tag exists yet, but `GitVersion.yml`'s `next-version` sets 1.0.0 and `Build-Installer.ps1` looks for `changelogs/<X.Y.Z.N>.md`, then `changelogs/<X.Y.Z>.md`, so the file it will need is known: `changelogs/1.0.0.md`, written now in PlanCake's style (one line, then a short list). The release step updates it if v1 changes before then.
- [x] The manual: check that Task 21's manual still matches what shipped (every setting, menu item and key), and update it with the `write-manual` skill's update mode if not.
  - As built: nothing under `src/`, `tests/` or `installer/` changed after the manual's commit. Every menu label in `MainWindow.cs` (the File, Torrent, View and Help items, with their keys after the tab), the window keys (Ctrl+V, Ctrl+Shift+P), F5 in Details, the hotkey's default, the tray icon's keys, and the labels of the Settings pages and dialogs are in `help/en/manual.html` as the code has them, so it wasn't updated.

### Review fixes (round 1)

What the first review of the finished branch changed, against the tasks above:

- Fail closed when the settings weren't read (Task 6): a damaged or unreadable `settings.json` gives the defaults with VPN protection on and no adapter, so nothing starts until the user chooses; the first-run prompt says the settings couldn't be read. Seeding goals outside the Settings page's ranges go back to their defaults.
- Restoring (Task 5): one torrent that fails to come back, for any reason, is skipped and kept in `torrents.json` as it was; a list that can't be loaded is read three times, half a second apart, then never saved over, and the main window says in an error box (when it's shown and free) that the list couldn't be read and torrents added now won't be kept. Restored torrents wait in the block set until the first start, or while blocked, as added ones do, so they show Blocked by VPN rather than Paused. Removing with files (Task 13) deletes them one by one, so a file another program holds stays, the torrent goes, and the message says how many files are left. The exit save runs whatever stopping throws.
- The kill switch (Task 7): a changed address while protected is reported as Blocked, then Protected again, so the user gets VPN lost and VPN back, except after another adapter is chosen in Settings, which stays Protected through the rebind; whether a block stops the engine follows whether it's stopped already, not the state; reasons and Settings problems are fixed translated sentences, the exception in the log only. A failed hold or release for a metered network (Task 8) is tried again on the next check.
- Updates (Task 20): `CheckAsync` returns an `UpdateCheckResult` and the main window says what it found; `IUpdateReporter` and `Ui/UpdateReporter` are gone. The appcast and installer downloads are bound to `BindAddress` like the torrents (`BoundAppCastDownloader`, `BoundFileDownloader`). An update the quiet check finds while the window is busy or hidden is announced when the user comes back, never opened over them; the dialog's title names the version.
- Removed as unused: `SettingsService.Changed` and `SettingsChangedEventArgs` (Task 6), `EngineBuilder.ToListenSettings` (Task 3), `BindAddress.IPv4`/`IPv6`, `TorrentEntry.IsHeld`, and `TrayIcon.SetCloseToTray` (Tasks 15 and 16): close to tray is read from the settings each time. `AddFlow` is `TorrentAdder` and `ToastSink` is `ToastPresenter`.
- Shared helpers: `Utils/AtomicFile` (both JSON files), `Ui/GuiThread.Post`, `Ui/ListLayout.Fit`, `Services/SubclassedWindow` (the hotkey's and the tray icon's hidden windows), `StartupSequencer` (the startup order of Program). `EngineText` owns the 1024 unit and the number format.
- Accessibility: the Settings notes are their controls' accessible descriptions (`DescriptionProvider`), and the hotkey field isn't reported read-only; Add torrent's refusals are shown in a box; Apply says "Settings applied"; the tray menu's Pause all and Resume all also show a notification while the window is in the background; the torrent list's label has a mnemonic (T&orrents); the Columns list is named "Columns to show".

## Technical details

### Folder layout

The layout planned here grew while it was built, so it isn't kept up to date in this plan: CLAUDE.md's Structure section describes each folder, and `git ls-files src/Ondine` lists the files there are now.

### Data files

Everything lives in the data folder, `%APPDATA%\Oire\Ondine\`.
- `settings.json`
- `torrents.json`
- `torrents\<id>.torrent`: copies of added `.torrent` files.
- `cache\`: MonoTorrent's metadata and fast-resume data.
- `logs\`

### `settings.json` shape

```json
{
  "general": { "language": "System", "startWithWindows": false, "closeToTray": false,
               "downloadFolder": "C:\\Users\\<user>\\Downloads", "askBeforeAdding": false,
               "reserveDiskSpace": true, "showHideHotkey": "Ctrl+Alt+Shift+O",
               "checkForUpdatesOnStartup": true },
  "connection": { "port": 0, "maxConnections": 200, "downloadLimitKBps": 0, "uploadLimitKBps": 0,
                  "maxActiveDownloads": 0, "maxActiveSeeds": 0, "pauseOnMetered": true,
                  "seedingGoal": { "kind": "Never", "ratio": 2.0, "hours": 24 } },
  "vpn": { "enabled": false, "adapterName": null, "adapterId": null, "autoResume": false,
           "firstRunPromptShown": false },
  "notifications": { "finished": true, "vpnLost": true, "vpnBack": true, "errors": true,
                     "metered": true, "toasts": true, "sounds": true },
  "view": { "columns": ["Name", "Status", "Progress", "Size", "DownloadSpeed", "UploadSpeed",
                        "Seeds", "Peers", "TimeLeft", "Ratio"],
            "sortBy": null, "sortDirection": "Ascending", "filter": "All" }
}
```

`sortBy` is null for added order, or a column name.

### `torrents.json` shape

```json
{
  "version": 1,
  "torrents": [
    { "id": "<info hash hex>", "source": { "kind": "Magnet", "value": "magnet:?xt=urn:btih:…" },
      "saveFolder": "C:\\Users\\<user>\\Downloads", "skippedFiles": [],
      "userPaused": false, "pausedByBlock": false, "pausedByMetered": false,
      "noSpaceError": null, "resumedPastGoal": false, "added": "2026-11-25T10:00:00Z",
      "uploadedBytes": 0, "downloadedBytes": 0, "seedingSeconds": 0 }
  ]
}
```

For a `.torrent` file, the source is `{ "kind": "File", "value": "torrents\\<id>.torrent" }`. `resumedPastGoal` is set when the user resumes a torrent past its seeding goal, so the goal doesn't stop it again (Task 5).

### Kill switch flow

Each `Evaluate()` runs on an adapter change event, the 2-second timer or `Configure`, never two at once. Every change of `BindAddress` also swaps the HTTP handler.

**At startup,** with the switch enabled in settings, `BindAddress` is created Blocked and the engine is built with no listener and no DHT, before the first `Evaluate()`. The engine object exists, but nothing listens or sends, and torrents added before the first check go into the block set unstarted. With the switch off, `BindAddress` starts as Any.

- **Switch off:**
  - If it was on before: `BindAddress` is set to Any, then `RebindAsync(null, null)` ("any"), then `ResumeAfterBlockAsync()` if the block set isn't empty.
  - If the engine hasn't started: `StartAsync()`.
  - The state becomes Off.
- **Switch on, adapter missing or without an IPv4 address:**
  - If the engine is running or anything is bound: `BindAddress` is set to Blocked first, then `StopForBlockAsync()`, which first removes the listener and DHT, then stops the torrents.
  - The engine is never started in this state, and a torrent added now goes into the block set unstarted.
  - The state becomes Blocked, with the reason "<adapter> is not connected".
- **Switch on, adapter present, both addresses unchanged:** nothing happens; the state stays Protected.
- **Switch on, adapter present, an address is new or changed** (IPv4 or IPv6, or the switch was just turned on):
  1. If anything was bound or the engine is running, `BindAddress` is set to Blocked and `StopForBlockAsync()` runs first.
  2. `BindAddress` is set to the new addresses, and `RebindAsync(v4, v6)` runs. If that throws, the state becomes Blocked with the exception's message, and the evaluation stops.
  3. If the engine hasn't started: `StartAsync()`, which starts every torrent the user didn't pause.
  4. Otherwise, `ResumeAfterBlockAsync()` runs in two cases. One is that the switch was just turned on, because the user asked for this change. The other is recovery from an earlier Blocked state with automatic resume on. Otherwise the block set waits for the user.
  5. The state becomes Protected.

Two points the steps above leave implicit (settled in Task 7):
- **Turning the switch on while the adapter is missing** blocks at once; the torrents it stopped resume when protection is first reached, whatever the automatic-resume setting, because the user asked for the change. Choosing another adapter in Settings counts the same way. After that first protection, every later block is the VPN's doing.
- **An address change while protected counts as a block:** the torrents it stopped resume by themselves only with automatic resume on.

As built, `StopForBlockAsync()` sets `BindAddress` to Blocked as its own first step and `RebindAsync()` sets the new addresses itself, so the kill switch calls only the `IEngineControl` methods. A failed rebind leaves `BindAddress` Blocked.

What the user can do while blocked:
- **While Blocked:** Resume is refused, with the announcement "Resume blocked, your VPN is off".
- **While Protected:** resuming a block-paused torrent by hand takes it out of the block set.

`StateChanged` goes to `Notifier` (a notification, a `LiveRegion` announcement and the status bar) and to `TrayIcon` (the tooltip), always through `Application.Post`.

### Status mapping

From MonoTorrent's `TorrentState` to Ondine's status. Every value of the enum must appear here, and `StatusMapperTests` enforces that.
- `Metadata` → FetchingDetails, and so does `FetchingHashes` if the alpha has it.
- `Hashing` → Checking, and so does `HashingPaused` if the alpha has it.
- `Downloading`, `Starting` → Downloading.
- `Seeding` → Seeding.
- `Stopped`, `Stopping` and `Paused` → by the torrent's holds and plan, in this order: Error when it has the `NoSpace` hold (with its text), BlockedByVpn with the `Vpn` hold, PausedMetered with the `Metered` hold, Paused with the `User` hold, Queued when the planner queued it, otherwise Paused.
- `Error` → Error, with `ErrorText` from `Error.Exception.Message` in plain words. "Disk full", "Not enough disk space" and "Folder not found" are recognized from the exception types and from `DiskSpaceChecker`.

### Announcements

User actions go to `LiveRegion`, at medium priority:
- Added (with `_n`), already in the list, skipped items.
- Paused, resumed, removed, and "Resume blocked, your VPN is off" when a resume is refused.
- Peers refreshed, a column moved, a sort or filter chosen, the language changed.

Background events go to notifications (when on), Ondine's sounds (when on) and the status bar:
- Download finished.
- VPN lost: the warning icon, and a high-priority `LiveRegion` announcement when the window is in front.
- VPN back.
- Error, including "Not enough disk space" for a magnet link that turned out too big.
- Paused for a metered network ("Paused: metered network"), and the resume when the network is unmetered again.

## Post-completion

- **Screen reader pass, JAWS then NVDA:**
  - Ctrl+V with a magnet link and with copied files; check where the focus lands.
  - "Paused" is spoken after Ctrl+P, and "Resume blocked, your VPN is off" after Ctrl+P while blocked.
  - The "VPN lost" toast is read while another app is in front.
  - Every Settings tab, the hotkey field included, and the Columns dialog.
  - Changing the language: the window comes back in the new language with the same torrent focused.
  - The global hotkey from another app, and again to hide Ondine.
  - View → Show and Sort by, and what the list's name and status bar say.
  - Queued torrents with Maximum active downloads set to 1, and pausing on a metered network (Windows Settings → Network → set the connection as metered) (Done when: metered networks).
  - F5 in the Details dialog's Peers list.
  - The list's name is announced.
  - JAWS reads the focused row, and the focus and the reading stay put while the list updates every second (Done when: the main list).
  - With the kill switch on and a real VPN, unplugging it stops everything, and Ctrl+P says "Resume blocked, your VPN is off" (Done when: the kill switch); the leak test below covers the traffic.
  - The Update available dialog and its progress.
  - Reaching the tray icon with Windows+B, then Enter, Space, and the Applications key or Shift+F10 for its menu (Ondine's own icon, Task 15).
- **Sounds:** listen to the five sounds (see Task 15) and swap any that don't fit.
- **Toasts versus Do Not Disturb:** if the "VPN lost" toast is regularly missed, add Refractor back as the setting "Also speak VPN changes through the screen reader", using screen reader backends only.
- **Leak test:** run `docs/leak-testing.md` across the VPN list before the first release.
- **Icon:** an Ondine icon for the exe, the window, the tray and the installer; until then, a placeholder.
- **Release setup:** Azure Artifact Signing; the update signing key (the pair Task 20 made is kept as the release key at the owner's decision; its private half is backed up outside the repository and the machine; losing it strands every installed copy); `ondine.oire.dev` serving the appcast and installers, the winget manifest (`manifests/`), and the GitHub repository with a description and topics. Releases are built and published locally, as with PlanCake.
- **v2: incoming connections:**
  - UPnP and NAT-PMP when the kill switch is off. That means rebuilding the engine whenever the switch is toggled, because factories are fixed when the engine is built.
  - VPN-provider port forwarding while protected: Proton VPN's NAT-PMP through the tunnel, and AirVPN's forwarded ports, reported through `ReportedListenEndPoints`.
- **Feedback upstream:**
  - To wxKit: the gaps hit during this plan (`GetItemData`, `SortItems`, the task dialog's extras, tray keyboard access, the `HotKey` event, a sound class, and silent toasts).
  - To MonoTorrent: an engine-level bind-address option would make `Engine/Binding` mostly unnecessary.
- **When MonoTorrent's next stable release ships,** move off the alpha:
  - The settings become records, and `DhtEndPoint` gives way to the shared UDP listener bundle.
  - uTP becomes available through `ListenEndPoints`.
  - Rerun Task 3's tests, the `TorrentState` mapping test, and the leak test.
