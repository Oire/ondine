# Ondine

[![.NET build](https://github.com/Oire/ondine/actions/workflows/dotnet.yml/badge.svg)](https://github.com/Oire/ondine/actions/workflows/dotnet.yml)
[![License: Apache 2.0](https://img.shields.io/badge/license-Apache%202.0-blue.svg)](LICENSE)

An accessible BitTorrent client for Windows, with a VPN kill switch.

Ondine is deliberately simple. Paste a magnet link or open a `.torrent` file, and Ondine
downloads it, shows its seeds and peers, and then seeds it. There is no streaming, no media
playback and no search.

Like every Oire application, Ondine is built to work for everyone: everything works equally well
with the mouse, from the keyboard alone, and with a screen reader such as JAWS or NVDA.

What sets it apart is the **VPN kill switch**, for people who want their torrent traffic to go
only through their VPN. You pick the network adapter your VPN creates (WireGuard, AmneziaWG,
OpenVPN, the VPN built into Windows, or a proxy tool such as sing-box, v2rayN or Hiddify in TUN
mode), and every connection Ondine makes is tied to that adapter's address. When the VPN drops,
the address disappears, and nothing can leave through your normal connection. On top of that,
Ondine watches the adapter, stops at once when the address goes or changes, and never starts
without it. The kill switch is off by default; Ondine offers to turn it on the first time it
runs.

Ondine is in development: version 1 is not released yet.

## Building from source

You need the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0): `global.json`
pins it to 10.0.401 or a later patch of that feature band, the one CI builds with too. The build
also needs GNU gettext's `msgfmt` on your `PATH`, which compiles the translations:

```powershell
# once
winget install mlocati.GetText

dotnet restore Ondine.slnx
dotnet build Ondine.slnx
dotnet test --project tests/Ondine.Tests -- --filter-not-trait "Category=Screenshots"
dotnet format Ondine.slnx   # --verify-no-changes is what CI runs
```

The screenshot tests write images for review and run only on request, which is why the everyday
test command leaves them out.

Ondine runs on Windows 10 (version 2004) or later, x64. See `CLAUDE.md` for the conventions this
repository follows.

## License

Ondine is licensed under the [Apache License 2.0](LICENSE).
