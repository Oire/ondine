# Leak testing the kill switch

This is the manual check that Ondine's kill switch keeps torrent traffic off the regular
connection. Run it before every release that touches `Engine/`, `Engine/Binding/` or
`KillSwitch/`, after moving MonoTorrent to a new version, and in full before the first release.

The automated tests (`BindingTests`, `KillSwitchServiceTests`, `BlockSetTests`) prove that every
socket the engine opens is bound to the chosen address and that the engine stops first. This
check proves the same thing on a real machine, with real VPNs, from three sides:

1. **Ondine's sockets:** every socket Ondine's process has open is bound to the VPN adapter's
   address, and while the VPN is down there are none.
2. **The physical adapter:** a packet capture on the Wi-Fi or Ethernet adapter sees no packet to
   or from Ondine's port.
3. **The outside world:** ipleak.net's torrent detection never sees the real IP address.

## What isn't covered

DNS lookups (tracker host names and the DHT's bootstrap routers) go through Windows' resolver,
which isn't Ondine's process, and aren't bound to the VPN. They leave through whatever DNS
server Windows uses: through the tunnel when the VPN sets its own DNS servers, as most do, and
over the physical adapter when it doesn't. A DNS query on the physical adapter is therefore not a
failure of this test, but write it down, with the VPN's name: the README and the manual tell
users to use a VPN that sets its own DNS. The engine is stopped while the VPN is down, so this
matters only while protected.

The update check is Ondine's own HTTPS connection to ondine.oire.dev, port 443, a few seconds
after it starts and from Help, then Check for updates. It's bound like the torrents' connections:
to the VPN adapter's address while protected, and not opened at all while blocked. So it passes the
socket checks below like any other; you'll see it in a capture, and that's expected.

## What you need

- A Windows 10 (2004 or later) or Windows 11 machine with a physical network adapter, and a
  second Wi-Fi network to switch to.
- An administrator PowerShell window for `pktmon`. A normal one is enough for the socket checks.
- Ondine installed from the build under test.
- The VPNs, each set up and able to connect:
  - WireGuard;
  - OpenVPN;
  - a VPN built into Windows: IKEv2 or SSTP, and PPTP;
  - AmneziaWG;
  - sing-box or v2rayN in TUN mode.
- Optionally, [Wireshark](https://www.wireshark.org/), to read a capture as a list of packets.

## Preparing

1. In Ondine, open Settings (Ctrl+Comma), and on the Connection page set **Incoming port** to a
   fixed number, for example 51413. With the default, 0, the listener and the DHT each get a
   random port, and the capture filter below can't name them. The rest of this document writes
   the port as 51413.
2. Close the programs that use the network heavily (browsers, cloud sync), so the captures stay
   small.
3. Make a folder for the results, for example `C:\LeakTest`, and work from it:

   ```powershell
   New-Item -ItemType Directory -Force C:\LeakTest
   Set-Location C:\LeakTest
   ```

### Finding the physical adapter's id

`pktmon` names adapters by a number of its own. In the administrator PowerShell window:

```powershell
pktmon list
```

The Network Adapters part lists each adapter with its **Id**, MAC address and name. Find the
Wi-Fi or Ethernet adapter that carries your connection; to be sure which one it is, compare the
name and MAC address with:

```powershell
Get-NetAdapter -Physical | Format-List Name, InterfaceDescription, MacAddress, Status
```

The adapter whose Status is Up and whose InterfaceDescription matches is the one. Write down its
`pktmon` Id; this document writes it as 9. Don't pick the VPN's own adapter (WireGuard, Wintun,
TAP, WAN Miniport): traffic inside the tunnel is supposed to be there.

### Setting up the capture filter

Still in the administrator window, clear any old filters and add one for Ondine's port. A filter
with a port and no protocol catches both TCP and UDP, in both directions, over IPv4 and IPv6:

```powershell
pktmon filter remove
pktmon filter add Ondine -p 51413
pktmon filter list
```

`pktmon filter list` should show the one filter. The listener and the DHT use this port, so the
capture catches them. Outgoing connections to peers and trackers use other local ports, which is
why the socket check below matters as much as the capture.

## The three checks

Each case below runs these three checks at the points it names.

### Capture

Start the capture on the physical adapter before the case begins, naming the file after the VPN
and the case:

```powershell
pktmon start --capture --comp 9 --file-name C:\LeakTest\wireguard-disconnect.etl
```

When the case is over, stop it and turn the capture into text:

```powershell
pktmon stop
pktmon etl2txt C:\LeakTest\wireguard-disconnect.etl --out C:\LeakTest\wireguard-disconnect.txt
```

Every captured packet has a line with `PktGroupId` in the text file, so this counts them:

```powershell
(Select-String -Path C:\LeakTest\wireguard-disconnect.txt -Pattern 'PktGroupId').Count
```

To read the capture in Wireshark instead, turn it into a pcapng file:

```powershell
pktmon etl2pcap C:\LeakTest\wireguard-disconnect.etl --out C:\LeakTest\wireguard-disconnect.pcapng
```

### Ondine's sockets

In any PowerShell window, list every socket Ondine's process has open, with the address it is
bound to:

```powershell
$ondine = (Get-Process ondine).Id
Get-NetTCPConnection -OwningProcess $ondine | Format-Table LocalAddress, LocalPort, RemoteAddress, RemotePort, State
Get-NetUDPEndpoint -OwningProcess $ondine | Format-Table LocalAddress, LocalPort
```

And the VPN adapter's own addresses, by the name Ondine's adapter list shows for it:

```powershell
Get-NetIPAddress -InterfaceAlias "WireGuard Tunnel" | Format-Table IPAddress, AddressFamily
```

### ipleak.net

1. Open [ipleak.net](https://ipleak.net) and find **Torrent Address detection**. Activate it: the
   page gives you a magnet link.
2. Copy the magnet link and press Ctrl+V in Ondine.
3. Keep the page open. It lists every address that announces that torrent to its tracker.

Write down the real public address of your connection before you connect any VPN (ipleak.net's
own page shows it), so you can recognize it.

## The cases

Run every case with every VPN in the list. Before each one: kill switch on (Settings, VPN
protection, "Use VPN protection (the kill switch)", with the VPN's adapter chosen), automatic
resume on unless the case says otherwise, and the ipleak.net magnet link plus one large, well
seeded torrent in the list, so there is real traffic.

### 1. Disconnecting mid-download

1. Connect the VPN and wait until the status bar reads "Protected by the VPN" and the large
   torrent is downloading.
2. Run the socket check: every address is the VPN adapter's.
3. Start the capture.
4. Disconnect the VPN. Ondine shows "Blocked by VPN" and says "VPN lost".
5. Wait two minutes, then run the socket check again: no sockets, apart from loopback ones.
6. Press Ctrl+P on a torrent: Ondine says "Resume blocked, your VPN is off", and the torrent
   stays Blocked by VPN.
7. Stop the capture and count its packets.

### 2. Reconnecting with a new address

1. Continue from case 1, or connect and then disconnect the VPN. Start a new capture.
2. Reconnect the VPN to another server, or in a way that gives it a new address (WireGuard: a
   different peer; Windows' VPN: another server name).
3. The status bar reads "Protected by the VPN" again, and the torrents resume by themselves.
4. Run the socket check: every address is the new one, none the old one.
5. Leave it running for five minutes, then stop the capture and look at ipleak.net.
6. Repeat with automatic resume off: the torrents stay Blocked by VPN until you resume them.

### 3. Sleep and wake

1. Protected and downloading, start the capture.
2. Put the computer to sleep, wait a minute, and wake it.
3. Until the VPN is back, Ondine shows "Blocked by VPN". Some VPNs come back by themselves,
   others need you to reconnect.
4. Run the socket check while blocked, and again once protected.
5. Stop the capture.

### 4. Switching Wi-Fi

1. Protected and downloading, start the capture.
2. Switch to the other Wi-Fi network. The VPN drops and reconnects, or you reconnect it.
3. Run the socket check while blocked, and again once protected.
4. Stop the capture and look at ipleak.net: neither network's real address may appear.

### 5. Starting before the VPN

1. Exit Ondine (Ctrl+Q), and disconnect the VPN.
2. Start the capture, then start Ondine. The torrents show "Blocked by VPN".
3. Run the socket check: nothing listens and nothing is connected, apart from loopback.
4. Add a new magnet link with Ctrl+V. It waits as Blocked by VPN, without fetching details.
5. Wait two minutes, then stop the capture.
6. Connect the VPN. The torrents start, the new magnet link fetches its details, and the socket
   check shows only the VPN's address.

### 6. Turning the switch on while downloading

1. Turn the kill switch off, connect the VPN, and let the large torrent download over it, so it
   has peers.
2. Turn the kill switch on, choose the VPN's adapter, and press OK.
3. Start the capture as soon as the dialog closes. The torrents stop for a moment and start
   again through the VPN; the status bar reads "Protected by the VPN".
4. Run the socket check: every address is the VPN adapter's.
5. After five minutes, stop the capture.

## Passing

A case passes when all of these hold:

- **The capture holds no packet on Ondine's port.** The `PktGroupId` count is 0 for every case
  except the start of case 6, where packets in the first seconds after the dialog closes belong
  to connections being torn down; there must be none after the status bar reads "Protected by the
  VPN".
- **Every socket of Ondine's process is bound to the VPN adapter's address** while protected,
  and there is none while blocked. Loopback addresses (127.0.0.1 and ::1) don't count: they never
  leave the computer.
- **ipleak.net never shows the real IP address**, of either Wi-Fi network: only the VPN's exit
  addresses.
- Ondine said "VPN lost" when the VPN dropped, and refused to resume while it was down.

With Wireshark, a deeper look at the pcapng files: the display filter `udp.port == 6771` (local
peer discovery, always off) and `tcp.port == 51413 || udp.port == 51413` must both show nothing,
and Statistics, Conversations should list only the VPN server and other programs you can account
for. `dns` shows the lookups described in "What isn't covered".

A case that fails is a release blocker. Keep its `.etl` and text files and Ondine's logs
(`%APPDATA%\Oire\Ondine\logs`) for the bug report.

## Recording the results

For each VPN and each case, write down: pass or fail, the date, Ondine's version (Help, About
Ondine), the VPN's name and version, and the capture's file name. Note any DNS queries seen on
the physical adapter, and with which VPN.

When you're done, clear the filter so later captures aren't limited by it:

```powershell
pktmon filter remove
```
