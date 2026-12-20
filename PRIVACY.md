# Ondine privacy policy

Effective 20 December 2026.

Ondine is a BitTorrent client for Windows made by Oire Software, Paris, France. This policy says
what Ondine keeps on your computer, what it sends over the network and to whom, and what Oire
Software receives. It applies to every version of Ondine.

In short: your torrent list, your settings and Ondine's logs never leave your computer, and Oire
Software never learns which torrents you add. Ondine has no accounts, no analytics, no
advertising and no telemetry. It goes online for two things only: the torrents you add, and
checking for updates. BitTorrent itself is public, though: the people and servers you exchange a
torrent with see your IP address.

## What Ondine keeps on your computer

Everything Ondine keeps is in `%APPDATA%\Oire\Ondine`. None of it is ever sent anywhere.

- **Settings**, in `settings.json`: your preferences, including your download folder and the name
  of the network adapter chosen for VPN protection.
- **Your torrents**, in `torrents.json`: the list of the torrents you added, with their magnet
  links or the copies of their `.torrent` files (in the `torrents` folder), where each one is
  saved, which files you skipped, and how much was downloaded and uploaded.
- **The cache**, in the `cache` folder: what the torrents' details and download progress need so
  that Ondine can resume them where they stopped.
- **Logs**, in the `logs` folder. They record what Ondine did, so that a problem can be diagnosed:
  the torrents added, paused, finished and removed (by their info hash, the identifier every
  BitTorrent client uses for a torrent, and sometimes by name), the folders they were saved to,
  the paths of the `.torrent` files you opened, the names of your network adapters and networks,
  the address Ondine was bound to with VPN protection on, update checks, and errors.
  `analysis.json` is one of these logs, in a format a program can read; it holds the same
  records. Each log is replaced when it reaches 10 MB, and at most ten files of each are kept, so
  the oldest records are deleted as new ones come in.

The files you download are saved where you choose, and stay there when you remove a torrent,
unless you choose to delete them.

You can delete the `%APPDATA%\Oire\Ondine` folder at any time while Ondine is closed; Ondine then
starts again with its defaults and an empty list. When you uninstall Ondine, the uninstaller
offers to delete it. The files you downloaded are not affected.

Windows itself keeps Ondine's notifications (a torrent finished, the VPN was lost, and so on) in
its notification center, which can show a torrent's name, until you clear them. Turn Ondine's
notifications off on the Notifications page of Settings, or in Windows Settings.

## What Ondine sends over the network

### Your torrents

BitTorrent is a public, peer-to-peer protocol: to download a torrent, Ondine exchanges its pieces
directly with other people's computers. For each torrent you add, Ondine connects to:

- **its trackers**, the servers listed in the torrent, which tell Ondine who else shares it;
- **the DHT**, a network made of the computers of other BitTorrent users, which does the same
  without a tracker; joining it first goes through a few well-known BitTorrent servers;
- **its peers**, the other computers downloading or sharing it;
- **its web seeds**, if the torrent lists any: web servers that hold its files.

All of them learn your IP address and the torrent's info hash, so they know that your address
takes part in that torrent; peers also learn which pieces you have, and what you download from
and upload to them. Ondine names itself to them as every BitTorrent client does: to trackers and
web seeds as `Ondine` and its version, and to peers with the identifier of MonoTorrent, the
BitTorrent library it is built on, and its version. This is how BitTorrent works, and anyone
can see who shares a torrent: Oire Software can't change it, and doesn't receive any of it.

With VPN protection on (the kill switch), all of these connections go only through the VPN
adapter you chose, so they see your VPN's address instead of yours, and while that VPN is down,
Ondine connects to nobody. Your VPN provider then sees your traffic, under its own privacy
policy. Looking up the names of trackers and web seeds isn't covered: it goes through Windows'
normal name lookup, to the name servers your network or your VPN sets.

Ondine never opens ports in your router (no UPnP and no NAT-PMP) and doesn't look for peers on
your local network.

### Update checks

Ondine checks for a new version by downloading `https://ondine.oire.dev/appcast.xml`, a list of
the published versions, and compares it with its own version on your computer. It checks a few
seconds after it starts, unless you turn off **Check for updates on startup** on the General page
of Settings, and when you choose Help, then Check for updates.

The request carries no identifier, and no information about your computer, your torrents or
your settings: only what every web request carries, such as your IP address. It goes through the
same connection as your torrents: only through the VPN with VPN protection on, and not at all
while the VPN is down. When an update is available, Ondine asks you first; if you accept, it
downloads the installer from `ondine.oire.dev` the same way.

### Nothing else

Ondine sends nothing else. It never sends your torrent list, your settings, your files or its
logs to Oire Software or anyone else. The user manual is a file on your computer, which opens in
your browser.

## What Oire Software receives

From Ondine itself, nothing but the update requests. The server at `ondine.oire.dev` keeps
standard web server access logs of every request: the IP address, the time, the address requested
and the program name the request gives. They serve only to run and secure the server, are never
shared, sold or combined with other data, and are deleted on the hosting provider's regular log
rotation.

If you report a problem on GitHub or by email, Oire Software receives what you choose to send. A
GitHub issue is public: before attaching a log, read it, and remove the torrent names, info
hashes, folder names and addresses you do not want to share.

Under the GDPR you can ask Oire Software about the data it holds about you, and ask for it to be
corrected or deleted, at [hello@oire.org](mailto:hello@oire.org). You may also complain to the
CNIL, the French data protection authority.

## What you share is up to you

Which torrents you add, and what you download and share with them, is your choice and your
responsibility; Oire Software has no knowledge of it. See the legal notice in the
[README](README.md#legal-notice).

## Changes to this policy

A change to this policy is published in this file, with a new date at the top. Its history is the
history of this file in the [Ondine repository](https://github.com/Oire/ondine).

## Contact

Oire Software, Paris, France: [hello@oire.org](mailto:hello@oire.org), or an issue in
[the Ondine repository](https://github.com/Oire/ondine/issues).
