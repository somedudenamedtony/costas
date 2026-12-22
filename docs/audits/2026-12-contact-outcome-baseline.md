# Contact and automation outcome baseline (first pass, December 2026)

Roadmap story [#296](https://github.com/somedudenamedtony/costas/issues/296), epic
[#282](https://github.com/somedudenamedtony/costas/issues/282). First pass, 2026-12-22, from about four days of
schema-2 data. It sets the denominators and a baseline to compare later releases against; it does not yet support
conclusions about which workflow is better.

## Sources and limits

- `qso_attempt_started`, `qso_attempt_outcome`, `recommendation_outcome` and `contact_logged` from the Sentry mirror of
  the usage events, last 7 days to 2026-12-22. Attempt events exist only in v0.1.1143 and later (released
  2026-12-18); `contact_logged` is also sent by older builds.
- Attempts are counted at the FT8/FT4 contact sequencer, not at button clicks (`docs/usage-schema-2.md`). PSK and RTTY
  contacts are not attempts.
- Counts are events across anonymous installs. A handful of busy stations can dominate: there is no per-station
  breakdown, by design.

## Denominator and outcome definitions

| Term | Meaning | Count (7 days) |
|---|---|---|
| Attempt | One contact the sequencer started (a resumed contact is a new attempt) | 4,047 started, 4,041 ended |
| Transmitted | At least one transmission actually began in the attempt (`sent=yes`) | 3,157 of 4,041 (78 %) |
| Log requested | The engine asked the log to save the contact | 1,171 |
| Complete, not logged | The exchange finished with automatic logging off | 9 |
| Locally stored | A contact actually written to the database (`contact_logged`, any mode, any build) | 2,203 |
| Interrupted | Ended by the operator or a new call (`abandoned`), the target working someone else (`answered_other`), silence (`no_reply`), the watchdog, a guard refusal or a transmit fault | 2,861 |

Do not divide `contact_logged` by attempts: it includes PSK/RTTY, manual and late-sign-off log entries and builds
without attempt events. The success measure for the sequencer is **log requested / attempts ended**.

## Baseline by workflow

| Source | Attempts | Log requested | Share | Main other outcomes |
|---|---|---|---|---|
| Ranked (Next in line, clicked) | 2,182 | 410 | 19 % | abandoned 870, answered other 636, no reply 239 |
| Auto-call | 790 | 231 | 29 % | answered other 197, abandoned 190, no reply 124, watchdog 42 |
| CQ (someone answered my CQ) | 301 | 254 | 84 % | no reply 26, abandoned 21 |
| Answer (sequencer answered a caller) | 184 | 126 | 68 % | abandoned 39, no reply 18 |
| Call when free | 179 | 29 | 16 % | answered other 73, abandoned 45, no reply 26 |
| Manual (station not in a list) | 142 | 10 | 7 % | answered other 83, abandoned 38 |
| Resumed | 80 | 62 | 78 % | abandoned 12 |
| Repeat (worked list) | 78 | 5 | 6 % | abandoned 35, answered other 31 |
| Answer after (queued caller) | 50 | 33 | 66 % | abandoned 13 |
| Phone/tablet remote | 34 | 8 | 24 % | abandoned 18 |
| Raw decodes | 21 | 3 | 14 % | abandoned 13 |

By mode: FT8 974 of 3,484 attempts (28 %), FT4 197 of 558 (35 %). Successful attempts mostly finish in 1-3 minutes
when calling (ranked 304 of 410) and under a minute when answering (CQ 216 of 254).

Next in line position at the time of the call (`recommendation_outcome`, ranked clicks): first 197 of 979 (20 %),
2-5: 151 of 893 (17 %), 6+: 62 of 310 (20 %). Auto-call's first pick: 178 of 539 (33 %).

## Selection bias, read before comparing

- **Calling vs being called is not a fair comparison.** CQ and Answer start only once the other station has already
  called us, so they start much closer to a finished contact than a call to a station that has not heard us.
- **Auto-call vs ranked clicks**: auto-call runs unattended and cannot be "abandoned" by a second click as often; its
  higher share partly reflects fewer early interruptions, not better picks.
- **Rank position**: the operator chooses which row to click, and a station far down the list may be picked for a
  reason (needed country). Equal success by position does not show that the ranking has no value.
- **FT4 vs FT8**: FT4 users are a smaller, likely more contest-minded group; the 35 % vs 28 % gap is not a mode effect.

## Findings that point at workflow improvements

1. **"Abandoned" mixes two different things** (measurement). The engine reports an attempt that a new call replaced
   (`ReportReplacedAttempt`) as abandoned, the same as Esc. 870 ranked abandons cannot be split into "changed my
   mind" and "clicked the next station while waiting". Fix: count replaced attempts as their own outcome. Proposed as
   a separate PR (telemetry only; no change to what goes out over the air).
2. **Answered other before we even transmitted: 495 attempts** (453 FT8, 42 FT4, `answered_other` with `sent=no`). The
   target started working someone else between the click and our first transmission. This is a waiting-for-the-slot
   cost; it is worth checking how much of it comes from calls queued for the next same-parity slot. Any change to when
   Costas transmits needs the owner's sign-off (on-air behaviour).
3. **No reply after transmitting: 463 attempts.** Pairs with the reach data ("does this station hear me") already in
   the ranking. Look at whether `hears=unknown` stations dominate these once enough data exists.
4. **Call when free and Repeat rarely finish** (16 % and 6 %). Both target stations that are busy or already worked;
   check that their rows say why a call is likely to wait before spending more on them.
5. **Watchdog ends 42 auto-call runs.** Expected (the watchdog is a safety limit and still ends a run, by design).
   No change proposed.

## Prioritised improvements

| # | Improvement | Kind | State |
|---|---|---|---|
| K1 | Report replaced attempts as `replaced`, not `abandoned` | Telemetry | Proposed PR |
| K2 | Split `answered_other` with `sent=no` by whether the call was waiting for the next slot | Telemetry, then possibly on-air timing (owner sign-off) | Proposed |
| K3 | Re-run this baseline after two releases with K1, with per-mode and per-source shares and week-over-week change | Analysis | Scheduled with the next audit pass |

Recheck when K1 has been in a release for two weeks.
