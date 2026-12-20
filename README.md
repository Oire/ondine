# Ondine

[![.NET build](https://github.com/Oire/ondine/actions/workflows/dotnet.yml/badge.svg)](https://github.com/Oire/ondine/actions/workflows/dotnet.yml)
[![License: Apache 2.0](https://img.shields.io/badge/license-Apache%202.0-blue.svg)](LICENSE)

An accessible BitTorrent client for Windows, with a VPN kill switch.

Ondine is deliberately simple. Paste a magnet link or open a `.torrent` file, and Ondine
downloads it, shows its seeds and peers, and then seeds it.

Like every Oire application, Ondine is built to work for everyone: everything works equally well
with the mouse, from the keyboard alone, and with a screen reader such as JAWS or NVDA. Every
control has a visible label, every mouse action has a key, every yes-or-no question closes with
Escape meaning No, and Ondine tells your screen reader the result of each thing you do.

What sets it apart is the **VPN kill switch**, for people who want their torrent traffic to go
only through their VPN. You pick the network adapter your VPN creates, and every connection
Ondine makes is tied to that adapter's address. When the VPN drops, the address disappears, and
nothing can leave through your normal connection. On top of that, Ondine watches the adapter,
stops at once when the address goes or changes, and never starts without it. The kill switch is
off by default; Ondine offers to turn it on the first time it runs.

Ondine is in development: version 1 is not released yet.

## What Ondine is not

Ondine sticks to downloading and sharing. When a download is done, you open the files with the
programs you already use. So Ondine has:

- no streaming and no media player;
- no search for torrents;
- no labels or categories of your own, beyond the built-in Show filter;
- no portable version: it is installed, and keeps its data in `%APPDATA%\Oire\Ondine`;
- no macOS or Linux version: it runs on Windows only.

## Installing

Download the setup program from [ondine.oire.dev](https://ondine.oire.dev) and run it.

Requirements: Windows 10 (version 2004 or later) or Windows 11, x64. Nothing else: Ondine is a
single native program and brings everything it needs, so Setup downloads nothing.

Setup installs Ondine for everyone who uses the computer, so Windows asks for administrator
permission. It adds an Oire folder to the Start menu with two shortcuts: Ondine, and Ondine User
Manual. Leave the Ondine shortcut in place: Windows needs it to show Ondine's notifications.

Ondine checks for a new version a few seconds after it starts (turn that off with "Check for updates
on startup" on the General page of Settings), and from Help, then Check for updates. The check goes
through the same connection as your torrents: only through the VPN with VPN protection on, and not at
all while the VPN is down. Ondine installs only updates signed by Oire.

Ondine and its setup speak English, Russian, Ukrainian, French, Hebrew (with a right-to-left
interface) and German. Press F1 in Ondine for the full user manual in your language. The English
one is [in this repository](src/Ondine/help/en/manual.html).

### Opening torrents from your browser and File Explorer

Setup registers Ondine as a program that can open `.torrent` files and `magnet:` links, but it
never makes itself the default behind your back. If another torrent program already handles
magnet links, Setup leaves it alone. To have Ondine open them:

1. Open Windows Settings with Windows+I, then go to Apps, then Default apps.
2. Find Ondine in the list of apps and open it.
3. Choose Ondine for `.torrent` and for `MAGNET`.

On Windows 10, choose "Choose default apps by file type" and pick Ondine for `.torrent`, then
"Choose default apps by protocol" and pick Ondine for `MAGNET`.

From then on, opening a torrent elsewhere adds it to Ondine. If Ondine is already running, the
torrent goes to that copy, which comes to the front.

## Adding and following torrents

- **Paste:** copy a magnet link, or select `.torrent` files in File Explorer and press Ctrl+C,
  then press Ctrl+V in Ondine. Several magnet links, one per line, are added together.
- **Open:** Ctrl+O, File, then Open torrent file, or the Add torrent file button above the list.
- **Drop** `.torrent` files on the window, or open them from your browser or File Explorer.

Focus moves to the new torrent. The list shows Name, Status, Progress, Size, Download speed,
Upload speed, Seeds, Peers, Time left and Ratio, and updates every second without moving your
focus or reshuffling the rows. View, then Columns chooses which columns show and in what order,
and View, then Sort by sorts the list.

When a download finishes, Ondine tells you with a Windows notification and a sound of its own,
and the torrent goes on seeding until you pause or remove it, or until it reaches a seeding goal
(a ratio, or a number of hours) set in Settings.

## The kill switch

### Which VPNs work

Any VPN that appears in Windows as a network adapter works: WireGuard, AmneziaWG, OpenVPN, and
the VPN built into Windows (IKEv2 and SSTP, for example).

Proxy tools such as Xray, sing-box, v2rayN, Hiddify and Outline become a network adapter only
in their TUN mode. Turn on TUN mode in the tool first; until then, it doesn't appear in Ondine's
list of adapters.

### Turning it on

Connect your VPN, open Settings with Ctrl+Comma, go to the VPN protection page, check "Use VPN
protection (the kill switch)", and choose your VPN in the list of adapters. The list shows the
likely VPN adapters first and leaves out Windows' own internal adapters; check "Show all
adapters" if yours isn't there. The status bar then reads "Protected by the VPN".

### When the VPN drops

If the VPN disconnects, or reconnects with a different address, Ondine stops listening and
sending first, then stops your torrents, which show "Blocked by VPN". You get a "VPN lost"
notification and sound. While the VPN is down, Resume waits: Ondine refuses to resume a torrent
and says "Resume blocked, your VPN is off". A torrent you add meanwhile waits too.

When the VPN comes back, the torrents it stopped start again by themselves only if "Automatically
resume torrents when the VPN is back" is checked; otherwise you resume them. Torrents you paused
yourself always stay paused.

### Good to know

- **DNS isn't covered.** Ondine's own connections go only through the VPN adapter, but looking
  up names, such as tracker addresses and the DHT's first contacts, goes through Windows' normal
  name lookup. Most VPNs set their own DNS servers; use one that does, or check your VPN's DNS
  setting.
- **PPTP isn't private.** The kill switch works with a PPTP connection, but PPTP's encryption is
  broken, so it doesn't keep your traffic private. Prefer WireGuard, OpenVPN, IKEv2 or SSTP.
- The kill switch makes sure your torrent traffic leaves only through the VPN you chose. Whether
  that VPN keeps your traffic private is up to the VPN.

How the kill switch is tested before each release is in
[docs/leak-testing.md](docs/leak-testing.md).

## Incoming connections

Ondine connects to peers on its own, but peers can connect to you only if your router lets them
in. Ondine never opens ports in your router by itself: it uses neither UPnP nor NAT-PMP, and it
doesn't look for peers on your local network either.

- **Without a VPN:** on the Connection page of Settings, set "Incoming port" to a fixed number
  (the default, 0, picks a random port, which you can't forward). Then, in your router, forward
  that port to your computer for both TCP and UDP. The manual walks through it.
- **With the kill switch on:** a port forwarded in your router does nothing while your traffic
  goes through the VPN. If your VPN provider offers port forwarding, set it up there, and put the
  same number in "Incoming port".

## The queue, metered networks and the Show filter

- **Active-torrent limits:** "Maximum active downloads" and "Maximum active seeds", on the
  Connection page of Settings, keep the rest Queued; a queued torrent starts as soon as a place
  frees up. Both are 0, no limit, unless you change them. Resuming a queued torrent yourself
  starts it at once.
- **Metered networks:** with "Pause on metered networks" on (the default), torrents pause while
  Windows reports your connection as metered, such as a phone hotspot, and resume when it isn't.
  You can still resume one yourself. Ondine judges by your real connection, not by your VPN.
- **The Show filter:** the Show box above the list, or View, then Show, shows All, Downloading,
  Seeding, Paused, or With errors. Ondine remembers the choice, and the list's name and the
  status bar say what is shown.

## Keyboard shortcuts

In the main window:

- Ctrl+V: add magnet links or `.torrent` files from the clipboard.
- Ctrl+O: open torrent files.
- Ctrl+P: pause or resume the selected torrents.
- Ctrl+Shift+P: pause every torrent, or resume them all if none is running.
- Delete: remove the selected torrents, keeping or deleting their files.
- Enter: open the focused torrent's details.
- Applications key or Shift+F10: the focused torrent's context menu.
- Ctrl+E: open the download folder.
- Ctrl+Comma: Settings.
- F1: the user manual.
- Shift+F1: About Ondine.
- Ctrl+Q: exit Ondine.

In the Details dialog, F5 on the Peers page refreshes the list of peers.

Anywhere in Windows, Ctrl+Alt+Shift+O shows Ondine, or hides it when it is in front. You can
change this key, or turn it off, on the General page of Settings.

Ondine's icon in the system tray answers the keyboard too: press Windows+B, move to it with the
arrow keys, then press Enter or Space to show Ondine, or the Applications key or Shift+F10 for
its menu (Show Ondine, Pause all, Resume all, Exit).

## Reporting a problem

Report problems on [Ondine's issues page](https://github.com/Oire/ondine/issues). Say what you
did, what you expected and what happened instead, and attach `Ondine.log` and `errors.log` from
`%APPDATA%\Oire\Ondine\logs`.

## Building from source

You need the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0): `global.json`
pins it to 10.0.401 or a later patch of that feature band, the one CI builds with too. The build
also needs GNU gettext's `msgfmt` on your `PATH`, which compiles the translations. Without it the
build fails, rather than build an Ondine that speaks only English.

```powershell
# once
winget install mlocati.GetText

./src/Ondine/locale/scripts/Check-Catalogs.ps1
dotnet restore Ondine.slnx
dotnet build Ondine.slnx
dotnet test --project tests/Ondine.Tests -- --filter-not-trait "Category=Screenshots"
dotnet format Ondine.slnx   # --verify-no-changes is what CI runs
```

`Check-Catalogs.ps1` rejects a catalog with fuzzy entries, which the build would silently leave
out. The screenshot tests write images of every window for review and run only on request, which
is why the everyday test command leaves them out.

The installer is built with [Inno Setup 6](https://jrsoftware.org/isinfo.php). Ondine is published
with Native AOT, which needs the Microsoft C++ linker: install Visual Studio or its Build Tools
with the "Desktop development with C++" workload.

```powershell
./installer/Build-Installer.ps1 -AllowDirty
```

It publishes a Release build and writes `installer/Output/ondine-v<version>-setup.exe`. Without
`-AllowDirty` it refuses to build from a working tree with uncommitted changes. The release
procedure is in `CLAUDE.md` (Releasing).

See `src/Ondine/locale/README.md` for the translation workflow and `CLAUDE.md` for the
conventions this repository follows.

## Privacy

Ondine has no accounts, no analytics, no advertising and no telemetry. Your torrent list, your
settings and Ondine's logs stay on your computer. Ondine goes online for the torrents you add, as
every BitTorrent client does, and to check for updates. Remember that BitTorrent is public: the
trackers and peers of a torrent see your IP address (your VPN's, with VPN protection on). The
details are in the [privacy policy](PRIVACY.md).

## Legal notice

Ondine is a tool, like a web browser or an FTP client: it downloads and shares the files of the
torrents you give it, and nothing else. It comes with no content, and it has no search for
torrents. Neither Ondine, nor its website, nor this repository hosts, indexes, links to or
recommends any torrent, and Oire Software never learns which torrents you add.

BitTorrent has many lawful uses: Linux distributions and other free software, public domain and
Creative Commons works, game updates, and files of your own. Downloading or sharing material
without the permission of whoever holds its rights is illegal in many countries.

- **You are responsible for how you use Ondine.** You alone decide what you download and share,
  and it is up to you to make sure you have the right to, under the laws that apply to you.
- **Seeding is sharing.** While Ondine seeds a torrent, it uploads it to other people. In many
  countries, sharing a work without permission is treated more severely than downloading it.
- **The kill switch is not a license or a disguise.** It keeps Ondine's traffic on the VPN you
  choose. It doesn't make anything legal that isn't, it doesn't make you anonymous, and your VPN
  provider still sees your traffic.
- **Oire Software doesn't endorse or encourage infringing copyright** or any other unlawful use of
  Ondine. Issues and requests about getting particular copyrighted content are closed.
- **No warranty, no liability.** As the [Apache License 2.0](LICENSE) says in its sections 7 and 8,
  Ondine is provided "as is", without warranties or conditions of any kind, and, unless the law
  that applies requires otherwise, neither Oire Software nor any contributor is liable for any
  damages that arise from using it or from being unable to use it. You use Ondine at your own
  risk.

Oire Software holds no torrents and no files shared with Ondine, so it can't remove them. A notice
about material shared over BitTorrent belongs with whoever shares or hosts it.

## License

Ondine is licensed under the [Apache License 2.0](LICENSE). The licenses of the components it
includes are in [THIRD-PARTY-NOTICES.txt](THIRD-PARTY-NOTICES.txt), which ships with it.
