# Changelog

All notable changes to Ondine are documented here. The format follows
[Keep a Changelog](https://keepachangelog.com/en/1.1.0/). Versions have four parts, `X.Y.Z.N`,
set by GitVersion and never written by hand: a `vX.Y.Z` tag opens a development cycle, `N` counts
the commits since it, and a release is the commit tagged `vX.Y.Z.N`, with the version it builds
as. Until that tag exists, the changes wait under Unreleased. The release notes shown in the
Update available dialog come from `changelogs/<X.Y.Z>.md`.

## [Unreleased]

The first version. Ondine is a deliberately simple BitTorrent client for Windows: paste a magnet
link or open a `.torrent` file, and it downloads, shows seeds and peers, and then seeds. It works
equally well with the mouse, from the keyboard alone and with a screen reader such as JAWS or
NVDA.

### Added

- **Add torrents every way**: press Ctrl+V with a magnet link or with `.torrent` files copied in
  File Explorer, press Ctrl+O or the Add torrent file button, drop files on the window, or open
  them from your browser or File Explorer, which hands them to the copy already running. Focus
  moves to the new torrent. Optionally, Ondine asks where to save each torrent and which of its
  files to download.
- **A list that stays put**: Name, Status, Progress, Size, Download speed, Upload speed, Seeds,
  Peers, Time left and Ratio, updated every second without moving your focus or reshuffling the
  rows. Choose the columns and their order, sort by any of them, and show only the torrents that
  are downloading, seeding, paused or have errors, from the Show box or the View menu.
- **Pause, resume and remove** from the keyboard and the menus: Ctrl+P for the selected
  torrents, Ctrl+Shift+P for all of them, Delete to remove a torrent with or without its files,
  Ctrl+E to open its folder. Your screen reader hears what Ondine did.
- **Details** for each torrent (Enter): its folder, size, trackers and comment, its files, and
  the peers you're connected to, refreshed with F5.
- **VPN protection, the kill switch**: with it on, every connection Ondine makes goes only
  through the VPN adapter you choose, so nothing leaves through your regular connection. Ondine
  never starts without the VPN, and stops everything the moment it drops or its address
  changes; torrents start again by themselves when it's back, if you want. Works with WireGuard,
  AmneziaWG, OpenVPN, the VPN built into Windows, and proxy tools in TUN mode. Off by default;
  Ondine offers it the first time it starts.
- **Seeding goals**: keep seeding, stop at a ratio, or stop after a number of hours. Ratio and
  seeding time count across restarts.
- **The queue**: limit how many torrents download and seed at once; the rest wait as Queued and
  start as soon as a place frees up.
- **Metered networks**: torrents pause while Windows says your connection is metered and resume
  when it isn't.
- **Disk space reserved when adding**: a torrent that doesn't fit is refused with both sizes,
  and each file takes its full size on disk at once, so a download can't fail halfway for lack
  of space.
- **Speed limits**, a connection limit, and a fixed incoming port for forwarding by hand.
  Ondine never opens ports in your router by itself.
- **Notifications and sounds** for finished downloads, a lost or restored VPN, errors and
  metered pauses, each with a sound of its own; every event, the notifications and the sounds
  can be turned off.
- **In the background**: a system tray icon that answers the keyboard (Windows+B, then Enter or
  the Applications key), closing to the tray, starting with Windows, and a global hotkey,
  Ctrl+Alt+Shift+O, that shows or hides Ondine from anywhere.
- **Six languages**: English, Russian, Ukrainian, French, Hebrew (right to left) and German.
  Changing the language applies at once, without a restart.
- **Automatic updates**: Ondine checks for a new version when it starts and from the Help menu,
  and installs only updates signed by Oire.
- **A user manual** in all six languages, opened with F1, and an installer that registers
  `.torrent` files and `magnet:` links without taking them over.
- **One native program**: Ondine is built with Native AOT and brings everything it needs, so it
  doesn't need the .NET runtime and Setup downloads nothing.
- **A privacy policy** ([PRIVACY.md](PRIVACY.md)) and a legal notice, in the README, the manual
  and the About box: what Ondine keeps and sends, and that you are responsible for what you
  download and share with it.

### Fixed

- **Real Windows notifications in the installed Ondine**: it showed old-style balloons from a
  temporary tray icon instead. Notifications now come under Ondine's own name, stay in the
  notification center, and can be set up for Ondine in Windows Settings.

[Unreleased]: https://github.com/Oire/ondine/commits/master
