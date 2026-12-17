# Two radios at once

Costas can run one window per radio, for example an HF rig and a VHF/UHF rig side by side. Each radio window has its
own settings, log, decode journal, sound devices, transmit levels and saved logins, and its own radio connection. The
two windows decode and transmit independently.

## Add a radio

1. Open **☰ › Radios…**.
2. Under **Add a radio**, type a name such as `IC-9700` and press **Add and open**.
3. The new window opens with its setup guide. Choose the radio and the sound devices for this rig.

**Start from this window** (on by default) copies your callsign, grid, station profiles, logbook settings and saved
logins (QRZ, LoTW, eQSL, Club Log, Wavelog and the others) into the new radio. The radio, the sound devices, the
transmit levels and the window layout start fresh, because they belong to the other rig. Untick it to start the new
radio with nothing at all.

A name can have letters, digits, spaces, `-`, `_` and `.`, up to 32 characters. It can't start or end with a space or a
dot.

![Radios](images/radios.png)

## Open a radio

**☰ › Radios…** lists every radio. The first one is the **Main radio**, the one Costas has always used. **Open** starts
a radio's window. **Show** brings a window that is already open to the front.

To start a radio from its own desktop shortcut, copy the Costas shortcut, open its **Properties** and add `--radio` and
the name to the end of **Target**:

```
"C:\Users\you\AppData\Local\CostasApp\current\Costas.exe" --radio IC-9700
```

Put the name in quotes if it has a space: `--radio "2 m rig"`. On Linux, start the AppImage the same way:
`Costas.AppImage --radio IC-9700`. A radio window's title bar shows its name.

You can't open the same radio twice. Starting a radio that is already open brings its window to the front.

## What each radio keeps

| | Each radio has its own | Shared by all radios |
| --- | --- | --- |
| Settings | Radio, sound devices, transmit levels, phone page and radio sharing ports, everything in Settings | |
| Log | Log, decode journal, saved audio, backups | |
| Logins | QRZ, LoTW, eQSL, Club Log, Wavelog, HRDLog, MQTT and phone page passwords | |
| Program | | The installed program and its updates |

The main radio keeps its data in `%LOCALAPPDATA%\Costas\`. Each other radio keeps its data in
`%LOCALAPPDATA%\Costas\radios\<name>\`. To remove a radio, close its window and delete its folder. Its saved logins
stay in Windows Credential Manager under names that start with `Costas:radio:<name>:`, and you can delete them there.

Contacts you make on one radio go into that radio's log only, so the other window doesn't count them as worked.
Uploads to QRZ, LoTW and the other logbooks go from each window as usual.

## Ports

Each new radio gets its own ports: the phone page on 8074, 8075 and so on, and radio sharing on 4533, 4534 and so on.
The main radio keeps 8073 and 4532. If a port is taken anyway, by another program or another window, Costas moves up
to the next free port and says so in Settings. The phone page then gives the new address, and the radio sharing line
gives the port to point your logger at. The page or sharing stays on that port until you change the port or restart
Costas.

WSJT-X UDP, ADIF UDP and the other logger links send from each window to the addresses in that window's Settings.

## Updates with two radios open

All radio windows run from the same installed program. The update replaces it, so before it starts, Costas asks every
other radio window to close. Each window closes cleanly: it releases PTT, stops rigctld and jt9, and saves its log.
When the update has installed, Costas opens those windows again.

A window that is transmitting or in a contact stays open, and the update waits. The update bar names that window, for
example *The Costas window for radio IC-9700 is on the air. Finish there, then press Update again.* The windows that
had already closed open again straight away.

A window that switches the radio off when Costas closes leaves it on when it closes for an update, as it does for
its own update.
