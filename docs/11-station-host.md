# 11 · Shared station host (desktop and headless)

Design for story [#299](https://github.com/somedudenamedtony/costas/issues/299), under epic
[#289](https://github.com/somedudenamedtony/costas/issues/289) (ARM64 feasibility and headless station architecture) and
initiative [#274](https://github.com/somedudenamedtony/costas/issues/274) (Costas Blackbox).

Status: **proposal**. Nothing here is built. Every step in section 9 is its own reviewed PR, and none of them changes what
the desktop app does or what goes out over the air. Section 11 lists the calls that need the owner.

Traced against `main` at `b2d4d1e` (2026-12-22). File references are to that commit. Work in flight on
`AppHost.OpenRigAsync`, `Transmitter`, `SetupViewModel` and the Localization files is described as it is on `main`.

## 1. Goal and limits

Blackbox runs Costas on a Raspberry Pi wired to the radio, with no screen, operated from a browser (the existing remote
page, later the tablet page of epic #293). The desktop app keeps working as it does today. Both must run **the same
station code**: the same `Session`, `Transmitter`, guards, decoder host, rig host, log and integrations. A second copy of
any of that would drift, and the drift would be in the code that keys a radio.

So the goal is one **station host** that owns a station, plus two thin shells:

- the **desktop shell** (today's Avalonia app), which adds windows, chimes and desktop notifications, the update
  splash and Velopack;
- the **headless shell**, a console program run as a Linux service, which adds service lifecycle and nothing visible.

Not in this design: the Pi feasibility numbers (story #295), network onboarding (#291), the tablet page and settings over
the web (#293), packaging and updates for the appliance (#292). Where this design depends on them it says so.

## 2. How it starts today

### 2.1 Start-up sequence

1. `Program.Main` (`src/Ft8Client.App/Program.cs`) runs Velopack's hooks, parses the command line, installs the
   last-chance handler (`LastChance`: log, crash report, release PTT within `ExitPttRelease.Deadline`), then calls
   `AppHost.StartAsync(cmd)` **before** Avalonia starts, and only then `StartWithClassicDesktopLifetime`.
2. `AppHost.StartAsync` (`AppHost.cs:390`): resolves the radio folder (`RadioFolders`, `--home`, `--radio`), runs the
   legacy folder migration, takes the single-instance lock (`SingleInstance.TryAcquire`), configures Serilog, loads
   settings, picks the text language (`Loc.UseAtStart`), starts crash reports, constructs `AppHost` (database,
   repositories, reference data, a `SimulatedRig` placeholder) and calls `InitializeAsync`.
3. `AppHost.InitializeAsync` (`AppHost.cs:441`) builds everything else in this order: secret migrations, jt9 lookup and
   `Jt9PersistentDecoder`, `StartupPlan` (replay or live), audio backend and devices, `Transmitter`, `TxLevelController`,
   `LogHold`, `DatabaseSessionLog`, `Session`, WSPR decoder, the session `WorkQueue`, `TxMeterMonitor` (SWR stop),
   band statistics queue, log index, `OpenRigAsync`, `KeyboardSession`, `SlotClock` + `SlotLoop`, then the services
   (QRZ, eQSL, Cloudlog, Club Log, HRDLog, WSPRnet, MQTT, PSK Reporter, RBN, DX cluster, LoTW, Hunt, most wanted,
   neighbour history, POTA, DXpeditions, SuperFox check, updates, usage, UDP, logger links, CAT share, radio power,
   radio controls, Flex accessories, **remote control**, recording), then the supervised loops (clock check, radio
   poll, audio device recovery, receive level, log backup, log copy) and the `Settings.Changed` handler.
4. `App.OnFrameworkInitializationCompleted` (`App.axaml.cs`) wires the UI: theme, `MainViewModel.Dispatch` and
   `.Shutdown`, notification backend, `MainWindow`, update splash, the UI-thread unhandled-error policy, single-instance
   "show" and "quit for update" requests, reopening radio windows after an update, `ShutdownReentryGuard`,
   `desktop.Exit → host.DisposeAsync()`, and on Linux SIGTERM/SIGINT/SIGHUP → `desktop.Shutdown()` with a 10 s fallback
   that disposes `ChildProcessGuard` and exits.
5. Shutdown is `AppHost.DisposeAsync` (`AppHost.cs:2024`): halt transmit first, restore RTTY-capped power, cancel loops,
   stop remote, CAT share and radio services, stop the slot loop, drain the work queues (so a contact being written
   reaches the log), close audio, release held log entries, stop the integrations, optional radio power-off, dispose the
   rig (rigctld), release the instance lock, stop jt9, the process guard, crash reports, and flush the log.

### 2.2 Who owns what

| Concern | Owner on `main` | UI coupling |
| --- | --- | --- |
| Folders, lock, logging, settings, language, crash reports | `AppHost.StartAsync` | none |
| Database, repositories, reference data | `AppHost` constructor | none |
| Audio devices, capture pump, recovery | `AppHost` (`OpenAudio`, `DeviceRecoveryLoopAsync`) | none |
| Radio (rigctld, DXLab, Flex), polling, follow-the-band | `AppHost` (`OpenRigAsync`, `RigPollLoopAsync`) | none |
| Decoding (jt9, wsprd) | `AppHost` → `Jt9PersistentDecoder`, `WsprdDecoder` | none |
| Slot timing, contact logic, transmit, guards, watchdog | `Session`, `Transmitter`, `SlotLoop` (`App/Engine`) | none |
| Integrations and their status lights | `App/Services/*Service` | none |
| Remote page (Kestrel, WebSocket, lease, sign-in) | `RemoteControlService`, `RemoteControl` (`App/Remote`) | two small ones, see 2.4 |
| Settings and credential **editing** | `SettingsViewModel`, `SetupViewModel` | by nature |
| Process lifetime, signals, unhandled UI errors | `Program`, `App.axaml.cs` | **yes** |
| Inbound UDP (Reply, Halt Tx, Configure, Highlight) | `MainViewModel.OnUdp` | **yes, see 2.3** |
| Caller and Hunt chimes and desktop notifications | `MainViewModel` | **yes, see 2.3** |

### 2.3 Avalonia coupling

The good news first. `AppHost`, everything in `App/Engine`, everything in `App/Remote` and every file in `App/ViewModels`
build without a single `using Avalonia`. The architecture doc's promise ("a headless core owns audio, timing, the radio,
station state and contact state", `docs/03-architecture.md`) mostly holds. Avalonia is used only by `Program`,
`App.axaml.cs`, `Views/*`, five appearance services (`AppSkin`, `SkinPalette`, `AppearanceService`, `WindowZoom`,
`UpdateSplashLook`), `ShutdownReentryGuard`, and `Localization/Tr.cs` + `TrConverter.cs`.

The coupling that matters is **station behaviour that only runs because a window exists**:

1. **Inbound UDP is handled in `MainViewModel.OnUdp`.** That includes **Halt Tx** from GridTracker, JTAlert and the
   like. A headless host built from `AppHost` alone would accept the UDP packet and do nothing with it. That is a missing
   stop path, so it must move to the station host before any headless build exists.
2. **Desk activity for the Tx watchdog** comes from `MainViewModel.Activity()` (calls `Remote.Control.DeskActivity()` and
   `Session.Activity()`). Headless has no desk, which is fine, but it means the remote lease is the only source of
   operator presence (section 7).
3. **Caller chime and caller/Hunt notifications** are raised in `MainViewModel.Apply` and `ShowHunt`. Headless has nothing
   to play them on; they become events the shell may or may not render.
4. **Lifetime**: `desktop.Exit` is what calls `DisposeAsync`; the POSIX signal handling posts to the Avalonia dispatcher;
   the UI-thread error policy (`UnexpectedErrorPolicy`) halts transmit on an unexpected error. Headless needs its own
   equivalents, and the halt-on-error must not be lost.
5. `MainViewModel.Dispatch` and `.Shutdown` are static hooks set by `App`. Station code must not call them.

### 2.4 What the remote page depends on

`RemoteControlService` takes `Session` (as `IRemoteTarget`, which `Session` implements directly), settings, secrets, the
clock, `HostTuning(AppHost)` for band and offset changes, a `RemoteContext` factory filled in by `AppHost`, radio power
and controls services, and `AppHost.SwitchProfileForRemoteUser`. Two references reach into the UI layer:

- `RemoteStateBuilder` builds the contact card with `ContactPanelViewModel.For(...)` (a static, Avalonia-free wording
  helper; the reuse is deliberate so the phone and desk say the same thing).
- `RemoteControl` reads `ViewModels.MainViewModel.TuneSeconds`.

Neither needs a window. Both move cleanly once the wording helper lives with the station code.

### 2.5 Platform gaps for a headless Linux box

| Piece | On a desktop Linux session | On a headless Pi service |
| --- | --- | --- |
| Credentials (`SecretStoreFactory`) | `secret-tool` (libsecret, needs a D-Bus session and an unlocked keyring) | **no keyring → `InMemorySecretStore`**: QRZ/LoTW/Club Log keys and the paired phones' token hashes are lost at every restart |
| Notifications | `FreedesktopNotifier` over the session bus | no session bus; must use `NullDesktopNotifier` |
| Audio | PortAudio over ALSA/Pulse/PipeWire | PortAudio over ALSA direct (no user session for Pulse/PipeWire); needs the `audio` group |
| Serial port | user in `dialout` | service user in `dialout` |
| jt9, wsprd, rigctld | bundled x64 jt9 (glibc 2.38), Hamlib from the distribution | arm64 builds needed; story #295 |
| Updates | Velopack AppImage / .deb | not Velopack inside a service; epic #292 |
| Single instance "show" and "quit for update" files | used by the window | ignored (no window to show; the updater is different) |
| Crash reports, usage | Sentry and Aptabase as configured | same code; defaults are an owner call (section 11) |

## 3. Proposed shape

```
                 +-------------------+          +------------------------+
                 |  Ft8Client.App    |          |  Ft8Client.Headless    |
                 |  desktop shell    |          |  service shell         |
                 |  Avalonia, VMs,   |          |  console exe, signals, |
                 |  Velopack, splash |          |  systemd notify/watchdog|
                 +---------+---------+          +-----------+------------+
                           |   IStationShell (lifetime, alerts, errors)  |
                           +--------------------+------------------------+
                                                |
                        +-----------------------v------------------------+
                        |  Ft8Client.Station  (no Avalonia, no windows)  |
                        |  StationHost  (today's AppHost, minus UI)      |
                        |  Engine/   Session, Transmitter, SlotLoop ...  |
                        |  Remote/   Kestrel page, lease, sign-in        |
                        |  Services/ integrations, UDP + inbound actions |
                        |  Localization/Loc (text only)                  |
                        +-----------------------+------------------------+
                                                |
             Core · Audio · Decoding · Rig · Data · Integrations · Modems  (unchanged)
```

- **`Ft8Client.Station`** (new class library): `StationHost` plus today's `App/Engine`, `App/Remote`, the non-visual
  `App/Services`, `Localization/Loc.cs` and the translation files, and the Avalonia-free wording helpers the remote page
  shares with the desk (`ContactPanelViewModel.For` and what it calls move as a plain formatter; the desk view model
  calls it). References the seven lower projects and `Microsoft.AspNetCore.App` (for Kestrel, as `App` does today).
  **Must not reference Avalonia** (architecture test).
- **`Ft8Client.App`** keeps `Program`, `App.axaml.cs`, `Views`, `ViewModels`, the appearance services, `Tr`/`TrConverter`,
  Velopack, the update splash, radio windows and desktop notifications. It references `Ft8Client.Station`.
- **`Ft8Client.Headless`** (new console exe, Linux): parses the same command line, builds a `StationHost` with a headless
  shell, runs until SIGTERM/SIGINT, stops it. References `Ft8Client.Station` only (plus Serilog's console sink if
  journald needs it). **Must not reference Avalonia** (architecture test).

### 3.1 The seam: `IStationShell`

One small interface the host is given at start. Everything the host needs from "whatever is around it" goes through it,
so the host never asks which shell it is in.

```csharp
public interface IStationShell
{
    /// The host asks to stop (settings "close on…", a fatal loop error). The shell runs its normal stop path.
    void RequestStop(string reason);

    /// Operator-facing alerts: a new caller, a Hunt match, a logged contact. Desktop plays chime/toast; headless ignores
    /// them (the remote page already shows callers and Hunt from the snapshot).
    void Alert(StationAlert alert);

    /// The notifier to use (desktop: platform toasts; headless: null notifier).
    IDesktopNotifier Notifier { get; }
}
```

Unexpected errors are **not** left to the shell. Today a UI-thread exception halts transmit through
`App.WatchForUnexpectedErrors`; in the new shape `StationHost` owns that halt (`StationHost.OnUnexpectedError`) and both
shells call it from their own error hooks, so headless cannot forget it.

### 3.2 Station actions in one place

Today the same operator action is reached three ways: desk commands in `MainViewModel`, remote commands through
`IRemoteTarget`, and UDP in `MainViewModel.OnUdp`. The UDP rules (`UdpReplyRule.Sender`, "Reply works only in FT8 and
FT4", "Configure selects but never calls") move into the station as `InboundUdpActions`, which calls `Session` and raises
a status line event for the shell. The desk keeps its selection/tab-switch side effect (Configure selects in Next in line)
by listening to that event. This is the only behavioural code that moves out of a view model, and it moves with its tests.

## 4. Process and service lifecycle

`StationHost` gets an explicit two-phase lifetime instead of "constructed in `StartAsync`, torn down in `DisposeAsync`":

| Phase | What happens | Failure handling |
| --- | --- | --- |
| **Acquire** | folders, single-instance lock, logging, settings, language, crash reports | lock held → `AlreadyRunningException` (desktop: bring the other window forward; headless: exit code 75, systemd does not loop on it, see below) |
| **Build** | database, reference data, decoder, audio, transmitter, session, services, remote | as today: a missing jt9, audio or radio is a red light, never a crash, and transmit is refused |
| **Run** | slot loop and supervised loops | `LoopSupervisor` restarts loops; rigctld/jt9 restart with back-off as today |
| **Stop** | exactly today's `DisposeAsync` order: **halt transmit first**, restore power, stop inputs, drain work queues, stop services, rig, lock, jt9, guard, flush | each step guarded; a stop that overruns its deadline still disposes `ChildProcessGuard` (kills rigctld/jt9) |

The crash path (`Program.LastChance`, `ReleasePtt`, `CrashTransmitter`) moves to `StationHost` as a static last-chance
helper both shells install first thing, so "PTT released on any crash" is one tested implementation.

### 4.1 Desktop shell

Unchanged behaviour. `Program.Main` calls `StationHost.StartAsync(cmd, desktopShell)` then starts Avalonia;
`desktop.Exit` calls `host.StopAsync()`. Signals, `ShutdownReentryGuard`, quit-for-update and reopen-after-update stay in
`App.axaml.cs` because they are about windows.

### 4.2 Headless shell

- Runs as a systemd service under its own user (`costas`, in `audio` and `dialout`), `Type=notify`. `READY=1` is sent
  after **Build**, so `systemctl start` returns once the station is up (or up with red lights).
- SIGTERM/SIGINT: `StopAsync` with a 15 s deadline (`TimeoutStopSec=20` leaves margin); if it overruns, dispose
  `ChildProcessGuard` and exit 1, as the desktop's 10 s fallback does today.
- `WatchdogSec=` with `WATCHDOG=1` sent from the slot loop's heartbeat, so a wedged slot thread gets the process
  restarted. On restart the radio is unkeyed by the Stop path or, if the process was killed, by rigctld dying with it
  (it is in the guard).
- `Restart=on-failure`, `RestartSec=5`, `StartLimitBurst=5` per 10 min. Exit code 75 (instance lock held) is listed in
  `RestartPreventExitStatus` so two services pointed at one folder do not fight.
- **Nothing transmits because the process started or restarted** (rule 1). CQ, Auto-call, Call when free, a queued
  caller and the WSPR beacon are operator actions and are never restored from disk. After a restart the station
  receives, and the remote page says it restarted.
- Logs: Serilog to the same rolling files under the data folder, plus warnings and errors to stderr for journald.

## 5. Configuration and credential storage

- **One data folder per station**, same layout as today (`AppPaths`: `costas.db`, `settings.json`, `logs/`, `wav/`,
  `cache/`, `backups/`, journal). Headless default root: `/var/lib/costas` (systemd `StateDirectory=costas`), overridable
  with the existing `--home`. No new format: a desktop folder copied to the Pi opens there.
- **One writer.** Settings are changed only through `AppSettingsAccessor.Update` inside the process that holds the lock.
  On desktop the Settings and Setup windows call it; on headless the only editor will be the web page (#293). Until #293
  exists, headless is configured by copying a `settings.json` made on a desktop, or by the remote page's existing
  controls (band, offset, profile, radio controls). The design adds no settings-over-HTTP endpoint; that belongs to #293
  with its own review of who may change what.
- **Headless-only settings** go in a new `Headless` section of `settings.json` (e.g. remote page always on, bind
  address), ignored by the desktop. Remote must be **on** for headless to be usable; today it is off by default, so the
  headless shell turns it on at start without writing the desktop default.
- **Credentials**: rule 7 says the OS credential store. A headless Pi has none that works without a logged-in session
  (section 2.5), and `InMemorySecretStore` silently forgets the QRZ/LoTW/Club Log keys and every paired phone at each
  restart. This needs an owner call (section 11, item 1). The recommendation is a `SystemdCredentialStore`: secrets
  encrypted with `systemd-creds` (host key in `/var/lib/systemd/credential.secret`, TPM2 when present) in a file only
  the `costas` user can read, behind the same `ISecretStore` interface, chosen only by the headless shell. Never in
  `settings.json`, never logged (unchanged).

## 6. Station data ownership

- The **single-instance lock** (`costas.lock`, exclusive on Linux too) remains the one rule: one process per data folder.
  The desktop app and the headless service on the same machine pointed at the same folder cannot both run; the second
  one exits (desktop: shows nothing new; headless: exit 75, not restarted).
- The database has one writer (the host). Long work stays off the slot thread on the existing queues (`WorkQueue`
  "SessionWork" and "BandStats"); nothing about SQLite changes (busy timeout and batching from PR #192 stay).
- **SD-card wear** is a headless concern: the WAV archive (`RecordingService`), the decode journal and daily backups write
  continuously. The headless shell sets conservative retention by default (recording off unless asked, journal and
  backups capped). The numbers come from #295's measurements, not from this design.
- Logs leave the box only through the existing integrations (QRZ, LoTW, Club Log, Cloudlog, eQSL, HRDLog, UDP loggers,
  MQTT). The ADIF log copy in `backups/` is how an operator takes the log away; the web page will offer it under #293.

## 7. Single radio authority

**Rule: exactly one `StationHost` holds the radio, its audio devices and the transmit path, and every request to transmit,
from any source, goes through that host's `Session` → `Transmitter` guard chain.** Concretely:

- The host owns rigctld (or the DXLab / Flex connection), the serial port, the audio input and output. The lock in
  section 6 stops a second host on the same folder; a second host on *another* folder pointed at the same COM port is
  already refused by the OS port lock and shows as a radio fault, as today.
- **CAT share** (`CatShareServer`) stays read-only for other programs: it never keys or retunes (`CatShareRequest`).
- Sources of operator intent, all ending in `Session`:
  - desk (desktop shell only): view model commands → `Session`, with `Activity()` for the watchdog;
  - remote page: `RemoteControl` → `IRemoteTarget` (= `Session`) under the **control lease**;
  - inbound UDP: `InboundUdpActions` → `Session` (Halt always honoured; Reply only for a recent CQ or caller);
  - automation already in the engine (Auto-call, Call when free, CQ repeat, WSPR beacon), each started by one of the above.
- **Headless control rules.** With no desk, the remote lease is the only operator presence:
  - the Tx watchdog stays capped at `ControlLease.WatchdogCapMinutes` (3 min) whenever a phone holds control, as today,
    and there is no desk to lift the cap;
  - lease silence for 15 s halts transmit (`RemoteControl`'s 250 ms check), as today;
  - **with no phone holding the lease, nothing new can start**: no source of operator intent exists. A contact already
    finishing under the "finish the contact" rule (PR #95) finishes, then the station only receives.
  - UDP Halt Tx is honoured; UDP Reply requires a phone holding the lease (otherwise a program on the LAN could start a
    transmission with no operator present). This is a tightening for headless only; desktop UDP is unchanged.

## 8. Transmit interlocks that must survive

All of these live in station code already, which is why the split is safe. The migration moves them, never edits them,
and the tests in section 10 run them against both shells.

| Interlock | Where on `main` |
| --- | --- |
| Transmit only after an operator action; nothing at start-up | `Session` command entry points; `StartupPlan`; no restore of CQ/beacon |
| Build-level disable (`DisabledReason`), no audio, dead or muted output | `Transmitter.GuardRefusal` |
| Radio fault → refuse; any rig or audio fault during Tx → PTT off first | `Transmitter`, `TxGuardInput.RigFault`, rigctld supervision |
| Band edge and licence check, off-band dial refuses | `FrequencyTable.TransmitAllowed` via `Transmitter` |
| Clock off by more than 2 s | `ClockEstimate.TransmitAllowed` via `Transmitter` |
| Message cannot be encoded exactly → refuse, say why | `Transmitter` (`"message"` refusal) |
| Split rules (CAT needed, DXLab limits, split changed after keying) | `Transmitter` |
| Tx watchdog, remote cap 3 min, lease-loss halt 15 s | `Session` (`WatchdogExpired`, `SetWatchdogCap`), `RemoteControl`, `ControlLease` |
| High SWR stop | `TxMeterMonitor.SwrTripped` → `Session.HaltAsync` (wired in `AppHost`) |
| Halt epoch (keying planned before a Halt is refused after it) | `Transmitter._haltEpoch` |
| PTT release on exit and on crash | `StationHost.StopAsync` (today `DisposeAsync`), last-chance helper (today `Program.LastChance`) |
| Halt on an unexpected error | today `App.WatchForUnexpectedErrors`; moves to `StationHost.OnUnexpectedError` (section 3.1) |
| Replay/simulation never keys a real radio (D9, PR #211) | `StartupPlan`, null output in replay |

## 9. Migration plan

Each step is one PR, behaviour-preserving, with its own tests, merged before the next starts. Steps 1 and 2 are small and
can land any time; step 3 is a large file move and should wait until the work on `AppHost.OpenRigAsync`, `Transmitter`,
`SetupViewModel` and Localization in the roadmap thread has merged, to avoid conflicts.

1. **Pull station behaviour out of `MainViewModel`.** Add `InboundUdpActions` (UDP Reply/Halt/Configure/Highlight rules)
   and `StationAlert` events next to `AppHost`; `MainViewModel` subscribes instead of deciding. Move the halt-on-error
   into `AppHost.OnUnexpectedError`, called by `App`. Tests: every UDP message type, Halt honoured in every state, Reply
   refused in PSK/RTTY, Configure never calls.
2. **Decouple the remote page from view models.** Move `ContactPanelViewModel.For`'s wording into a station-side formatter
   that both the desk VM and `RemoteStateBuilder` call; move `TuneSeconds` to a station constant. Test: the existing
   desk/phone wording tests pass unchanged.
3. **Create `Ft8Client.Station` and move code into it** (`git mv` only in one commit, namespace fixes in the next, no logic
   edits). `AppHost` becomes `StationHost` + a thin desktop wrapper; `IStationShell` introduced with the desktop
   implementation. Architecture tests: add `Ft8Client.Station` to `AllowedProjectReferences` (the seven lower projects),
   assert it has no Avalonia references, `Ft8Client.App` may add `Ft8Client.Station`. Move the engine/remote tests to a
   new `tests/Ft8Client.Station.Tests` (one test project per src project).
4. **Add `Ft8Client.Headless`** (Linux x64 and arm64): command line, headless shell, systemd notify and watchdog,
   signal-driven stop, headless control rules (section 7), the credential store chosen in section 11. Not shipped to
   users; built in CI only.
5. **Appliance packaging and updates** under epic #292, after #295 says go.

## 10. Test boundaries

- **Unit (Station.Tests):** everything that is in `App.Tests` today for engine, remote and services, moved, not rewritten.
  New: `InboundUdpActions`, `StationHost.OnUnexpectedError` halts transmit, last-chance helper releases PTT within the
  deadline, headless control rules (no lease → Reply refused, Halt honoured, watchdog cap stays), "nothing restored at
  start" (CQ, Auto-call, beacon, queued caller off after a restart with state on disk).
- **Architecture:** Station and Headless have no Avalonia reference; Headless references only Station (and logging);
  Station's I/O stays out of Core as now.
- **Shell parity:** one test fixture builds a `StationHost` with the simulated rig and null audio and drives it through
  (a) the desktop VM commands and (b) the remote WebSocket, asserting the same `Session` calls and the same refusals for
  every interlock in section 8.
- **Headless smoke test (Linux CI):** start `Ft8Client.Headless --simulate samples/ --home <temp>` as a child process
  (stopped only through its own process id), wait for `READY=1`
  through a fake `NOTIFY_SOCKET`, connect to the remote page, see decodes arrive, send SIGTERM, assert exit 0 within the
  deadline and that its jt9 children are gone. Deadlines of 10 s or more, no fixed sleeps.
- **Not automated:** real Pi audio, real radio, real systemd on Raspberry Pi OS. Those are #295 and #292, on hardware,
  with the results written into `docs/08-open-questions.md`.

## 11. Calls for the owner

1. **Credentials on headless.** Rule 7 wants the OS credential store; a headless Pi has no usable one. Options:
   (a) `systemd-creds` encrypted file readable only by the service user (recommended); (b) plain 0600 file;
   (c) no saved credentials on headless (integrations and paired phones need re-entry after every restart).
2. **Who may operate a headless station.** The remote page pairs with no code (owner decision 2026-10-25) and is LAN/
   Tailscale only. On a desktop someone is usually at the radio; on Blackbox the page is the only control. Whether
   Blackbox requires the optional sign-in or a pairing code (roadmap item A9) is your call; this design works with
   either.
3. **UDP Reply on headless** needs a phone holding control (section 7). Confirm, since it changes who can start a
   transmission.
4. **Headless on Windows?** Recommendation: Linux only (systemd, Pi). The desktop app on Windows is unchanged.
5. **Crash reports and usage metrics on headless:** same opt-out defaults as the desktop, or off until the operator turns
   them on from the web page.

## 12. Risks

- The move in step 3 touches most of `Ft8Client.App` by path. Done as a pure `git mv` commit it keeps history and blame;
  done mixed with edits it would conflict with every open PR. Schedule it in a quiet window.
- `ViewModels` and `Engine` share types today (`SessionSnapshot`, `ContactView`, `ConversationLine`). They move with the
  engine; view models keep referencing them from Station. No type is duplicated.
- If #295 finds that jt9 or audio on the Pi cannot meet slot timing, steps 4 and 5 stop. Steps 1 to 3 are still worth
  doing: they close the UDP Halt-only-in-a-window gap and make the station testable without the UI.
