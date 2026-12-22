# Rig compatibility and connection-fault triage matrix (first pass, December 2026)

Roadmap story [#297](https://github.com/somedudenamedtony/costas/issues/297), epic
[#285](https://github.com/somedudenamedtony/costas/issues/285). First pass, 2026-12-22. Telemetry alone never proves
that a radio model is defective; it tells us where to look and which fixtures to build.

## Sources and limits

- `radio_connect` and `radio_connect_repeat` from the Sentry mirror, last 7 days to 2026-12-22 (releases 0.1.995 to
  0.1.1143; the `link` property exists from schema 2). `radio_connect` is sent once per run for each radio and result;
  later identical results in the same run are `radio_connect_repeat` (the background reconnect every few seconds).
- "Radio fault" warnings in Sentry logs, last 14 days.
- Model names from Hamlib's `riglist.h` at tag 4.6.5 (the Windows bundle) and 4.7.0 (the FTX-1 bundle), and
  `rigctl -l` of Hamlib 4.5.5. Costas reports the Hamlib model number, never the port or the radio's serial number.
- Counts are runs, not operators. One station that cannot connect for a week can produce most of a row. A run that
  fails, is fixed in Setup and then connects reports both a failure and an ok.
- Sentry scrubs some values: `[x]` stands for a scrubbed model or rig name.

## Matrix

Fail share = failed / (ok + failed) first results. Repeats show how long failures last, not how many people.

| Hamlib id | Radio (Hamlib 4.6.5) | Link | ok | failed | Fail share | Repeats (failed) | Other |
|---|---|---|---|---|---|---|---|
| 3073 | Icom IC-7300 | serial (USB) | 127 | 37 | 23 % | 55 | no_port 4 (+22 repeats), recovered 8 |
| 2028 | Kenwood TS-480 (also the CAT protocol many SDR programs emulate) | serial / virtual COM | 20 | 31 | 61 % | 97 | recovered 2 |
| 1049 | Yaesu FT-710 | serial (USB) | 41 | 13 | 24 % | 28 | recovered 2, no_port repeats 4 |
| 1035 | Yaesu FT-991 | serial (USB) | 19 | 15 | 44 % | 32 | no_port 5 |
| 3087 | Xiegu X6100 | serial (USB) | 18 | 18 | 50 % | 29 | recovered 4 |
| 3091 | Xiegu X6200 | serial (USB) | 13 | 14 | 52 % | 0 | **recovered 10** (drops out and comes back) |
| 3088 | Xiegu G90 | serial | 21 | 13 | 38 % | 21 | no_port 4 |
| 1042 | Yaesu FTDX10 | serial (USB) | 25 | 3 | 11 % | 0 | |
| 1034 | Yaesu FTDX-1200 | serial | 21 | 2 | 9 % | 19 | |
| 3013 | Icom IC-718 | serial (CI-V interface) | 3 | 8 | 73 % | 33 | |
| 3078 | Icom IC-7610 | serial (USB) | 5 | 6 | 55 % | 21 | no_port 1 (+4 repeats) |
| 2 | Hamlib NET rigctl (another rigctld) | network | 8 | 11 | 58 % | 10 | |
| `[x]` | scrubbed, network models (FLRig, SmartSDR and similar) | network | 25 | 5 | 17 % | 0 | wrong_ptt 2, recovered 2 |
| 1043 | Yaesu FT-897D | serial | 4 | 5 | 56 % | 0 | |
| 1051 | Yaesu FTX-1 (Hamlib 4.7 numbering; Q900 in 4.6.5) | serial (USB) | 4 | 4 | 50 % | 5 | |
| 2039 | Kenwood TS-990S | serial | 0 | 4 | 100 % | 11 | |
| 2057 | not in 4.6.5's list (QRP Labs QMX in current Hamlib) | serial | 5 | 2 | 29 % | 8 | |
| 3085 | Icom IC-705 | serial | 9 | 2 | 18 % | 4 | |
| 1036 | Yaesu FT-891 | serial | 9 | 1 | 10 % | 7 | |
| 2054 | Thetis (Kenwood protocol) | network/virtual COM | 0 | 1 | 100 % | 10 | |
| 2051 | SDRplay SDRuno | virtual COM | 0 | 0 | | | no_port 3 (+7 repeats) |
| 1040, 1044, 2014, 1037, 2029, 2041, 4 | FTDX101D, FTDX101MP, TS-2000, FTDX-3000, K3, TS-890S, FLRig | mixed | 27 | 2 | 7 % | | |
| 3046, 2031, 3068, 3026, 2047 | IC-746PRO, TS-590S, IC-9100, IC-756, K4 | serial | 0 | 6 | | | one or two runs each |

Not set up (no radio chosen): 103 runs. VOX / audio only: 77 ok runs.

## What the matrix says, and does not

- **The IC-7300 has the most failures because it has the most users.** Its fail share (23 %) is close to the FT-710's
  (24 %) and below the share for all Hamlib radios (about a third). No model-specific problem is shown.
- **Kenwood TS-480 (2028) stands out**: 61 % of first results fail and failures repeat 97 times. The TS-480 protocol is
  what several SDR programs present on a virtual COM port, so a likely cause is the SDR program not running (or its
  virtual port not paired) when Costas starts. That is a hypothesis to test with a virtual COM fixture, not a finding.
- **Xiegu X6100/X6200** fail about half the time and the X6200 reconnects often (10 recovered). Its CI-V over USB is
  known to be sensitive to the radio's USB mode; check the Hamlib driver version first (X6200 is new in 4.6).
- **IC-718 (3013) and IC-7610 (3078)** have few runs but long failure streaks: classic "wrong CI-V address or baud"
  shapes on CI-V interfaces. Small numbers; one station each is possible.
- **Network rigctld (2)** fails more than half the time: the other rigctld is probably not running when Costas starts.
- The top residual Sentry log in 0.1.1143 is "rigctld is not running; restarting it" (415 lines in 30 runs). The
  much larger counts before 2026-12-17 (about 20,000 a day, 7 runs on 0.1.1026) stopped with the once-per-outage fault
  change in PR #260.

## Fault categories we can and cannot tell apart today

| Category | Today | Evidence the app already has |
|---|---|---|
| No radio chosen / no model / no port | Yes (`not_set_up`, `no_model`, `no_port`) | settings |
| Network-only model given a COM port | Yes (`wrong_port_type`) | `HamlibModel.SerialPortProblem` |
| Hamlib (rigctld) missing | Yes (`rigctld_missing`) | file lookup |
| Port missing (unplugged, renumbered) | **No**, reported as `failed` | the system's port list, already read for recovery |
| Port held by another program (Windows) / no permission (Linux) | **No**, `failed` | Hamlib's "IO error"/"Access denied" text; Setup's `SerialPortProbe` |
| Radio not answering (off, baud, CI-V address) | **No**, `failed` | Hamlib "Communication timed out", RPRT -5, our "did not answer in time" |
| Radio powered off | **No**, `failed` | Hamlib "Rig is not powered on", RPRT -20 |
| Bad Hamlib setting (`-C`) | **No**, `failed` | Hamlib "Config parameter error", "Invalid configuration" |
| Network program not running (FLRig, other rigctld, SmartSDR) | **No**, `failed` | "connection refused" |
| Reconnect after a drop | Yes (`recovered`) | |

## Next fixes and fixtures

1. **Name the category** (P0, built this cycle): classify the failure into the categories above, show one next step
   in the no-radio banner with Hamlib's text kept as detail, and send the category as `reason` with `radio_connect`.
   Then the next pass of this matrix can rank by cause instead of by model.
2. **Virtual COM fixture for SDR programs** (P1): a test that runs rigctld model 2028 against a port nobody answers on,
   checks the message says "start the SDR program", and that Costas keeps retrying without keying anything.
3. **Fixtures for USB removal and return** (P1, epic #285 criterion 3): the existing recovery path
   (`AppHost.RecoverRigAsync`) waits for the port to be listed again; add a test with the simulated port list for a
   radio unplugged during receive and during transmit (PTT released, fault shown, reconnect).
4. **Recheck X6200 reconnects** once the category is reported: if they are "no answer" mid-run, look at the read
   timeout for that driver.

Supported hardware as tested by hand: FT-710 (the owner's station), IC-7300 (a user's 100 W station) and FTDX10 (a user's report). Everything else in the table is "reported working by telemetry for some runs", not tested.
