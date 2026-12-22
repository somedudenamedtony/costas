# Audit: first-run station readiness and setup exits (first pass, December 2026)

Roadmap story [#294](https://github.com/somedudenamedtony/costas/issues/294), epic
[#281](https://github.com/somedudenamedtony/costas/issues/281). First pass, written 2026-12-22 from four days of
schema-2 data. Repeat it once a few weeks of releases have reported (see "What this pass cannot say").

## Sources and limits

- **Data:** the Sentry mirror of the usage events (`CrashReporter.Count`), last 7 days to 2026-12-22. Schema 2
  (`docs/usage-schema-2.md`) reached users in v0.1.1143 on 2026-12-18, so the setup and readiness events cover about four
  days. Aptabase holds the same events and is the primary store; its totals can differ.
- **Counts are events, not people.** Anonymous installs carry no identifier, so "11 closes" can be one operator closing
  the wizard 11 times. A wizard opened from the menu by a station that is already set up reports `first_time=no`.
- **Offline, opted-out and crashed runs send nothing.** Every rate below is a lower bound on the denominator.
- **Code:** `SetupViewModel`, `AppHost.OpenRigAsync`/`TrackReadiness`, `Transmitter` guards, `WhyQuiet`, `MainWindow`'s
  no-radio banner, at main `b2d4d1e`.
- Receive-only use is not counted as a failure anywhere here. An empty first slot is not called a failure either: a
  quiet band and a dead audio input look the same in these events.

## What the data shows

### Setup wizard, first-time runs (`setup_step_outcome`, `first_time=yes`)

| Step | Advanced | Back | Closed here | Blocked |
|---|---|---|---|---|
| Station | 39 | 0 | 11 | 1 (invalid callsign) |
| Radio | 50 | 2 | 6 | 4 (radio not found) |
| Audio | 44 | 19 | 1 | 0 |
| Transmit test | 31 | 14 | 2 | 0 |
| Clock check | 25 | 3 | 3 | 0 |
| QRZ | 24 completed, 1 skipped | 0 | 5 | 0 |

`activation_milestone`: 35 `first_run`, 37 `setup_completed` (existing installs record the milestone the first time
schema 2 sees it), 57 `rig_ready`, 55 `first_decode`, 48 `first_tx`, 39 `first_qso`.

### Radio test and search inside the wizard

- `setup_radio_test`: ok 53, no_answer 23, no_ports 8, not_found 7, stopped 6, port_busy 4.
- `setup_find_radio`: found 15, port_busy 11, not_found 6, unknown_model 4, stopped 4, no_ports 1.

### Transmit test tone (`setup_tone`)

- sent 167 (radio reported PTT on 147, cannot report 20, never "off"), **refused 106**. The refusal carries no reason,
  so the 39 % refusal rate cannot be split into radio fault, audio, clock or band edge.

### Every start (`app_started`, 632 starts)

- 122 starts (19 %) had `setup_complete=off`; 101 of those had no radio set up. Each of those starts reopens the wizard
  (`MainWindow` posts `setup` when setup is not complete), which explains most of the 81 `setup_closed` on the Station
  step: the same people closing it again.
- Decoder found on every start in the window (`decoder=found` 632 of 632).

### Running station (`radio_connect`, `tx_refused`, `receive_startup`, `station_readiness`)

- `radio_connect` results (once per run and result): ok 486, failed 211, not_set_up 103, recovered 35, no_port 25,
  wrong_ptt 2, plus 408 repeated failures counted separately. **`failed` has no category**: a busy port, a missing port, no answer, a bad Hamlib setting and a
  network server that is not running all report the same word, and the operator sees rigctld's raw text.
- `tx_refused`: radio_fault 120 (FT8 117, FT4 3), no_audio 19, output_muted 16, band_edge 10, clock 6, message 3, output_dead 1. These
  are guard refusals (the operator pressed a transmit control), not failed transmissions.
- `receive_startup`: first full FT8 slot decoded 131, empty 101, failed 1. Receive start-up is healthy where it runs.
- `station_readiness` reports **every combination seen during a run**, including the moments during start-up before
  audio and the radio have opened. "Input not ready" appears in 288 reports, but most are start-up transients, not
  stations that never heard audio. The event cannot answer "how many stations stay without a working input".

## Top failure paths, ranked

1. **Radio will not connect, and the message does not say why** (P0). 211 failed connections plus 408 repeats in seven
   days; the wizard's own test returns no_answer or port_busy in a quarter of runs. The banner shows "Radio not connected
   · rigctld is not answering: …" with Hamlib's own wording. The Setup wizard already knows how to tell a busy port
   from a missing one (`SerialPortProbe`), but the running app does not use any of that. Model detail is in the
   [rig compatibility matrix](2026-12-rig-compatibility.md).
2. **Transmit test refused with no recorded reason** (P0). 106 refusals vs 167 tones. The operator sees the guard's
   text ("Radio fault: …") but we cannot tell which guard, so we cannot rank fixes. Most likely the radio fault guard
   (it is 70 % of all `tx_refused`), but that is inference.
3. **Wizard closed on the first step and reopened every start** (P1). 11 first-time closes on Station, 122 starts with
   setup incomplete. We cannot tell whether these are people looking around before they set up, or people stuck on
   the callsign/grid (only one `invalid_callsign` block was recorded, so the validation is not the blocker).
4. **Back from Audio and Transmit test** (P2, watch). 19 first-time Backs from Audio and 14 from Transmit test. Most
   likely operators returning to the Radio step after a failed tone; not enough data to say.
5. **Readiness event counts start-up transients** (P1, measurement). Until it reports a settled state, "input not
   ready" cannot be used for prioritising audio fixes.

## Prioritised fixes (each a separate, reviewed PR)

| # | Fix | Story/epic | State |
|---|---|---|---|
| F1 | Name the radio connection problem (port missing, port busy, permission, no answer, bad setting, Hamlib missing, network program not running) with one next step in the banner, keep Hamlib's text as detail, and send the category with `radio_connect` | #281 criterion 2, #285 criterion 2 | Built in this cycle (see PR list on #294) |
| F2 | Send the refusing guard's kind with `setup_tone` refused (the same kinds as `tx_refused`) | #294 | Built with F1 |
| F3 | Report a settled `station_readiness` (once, a fixed time after start or at the first full slot) beside the transient one | #294, #281 criterion 1 | Proposed |
| F4 | When setup was closed before finishing, show a one-line "Finish station setup" banner instead of reopening the whole wizard on every start | #281 criterion 2 | Needs Tony's call: it changes what a new user sees on start |
| F5 | Add an audio input next step to the no-radio/no-audio banner when the input device is missing at start (today only `WhyQuiet` explains it, after 3 empty slots) | #281 criterion 2 | Proposed |

## What this pass cannot say

- Which radio models fail most, per operator rather than per event (needs weeks, and still no identifiers by design).
- Whether wizard closes are confusion or curiosity.
- Anything about first contacts by mode; that is #296.

Recheck after two or three releases with F1/F2 in them: the categories will then rank the radio problems directly.
