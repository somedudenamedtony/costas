# Mode and contest validation (#290), December 2026

Ticket: [#290 Mode and contest validation](https://github.com/somedudenamedtony/costas/issues/290). This note covers
its three criteria: what the simulated fixtures cover and what they don't, an on-air checklist for each mode, the new
keyboard outcome count, and what the usage counts say about demand.

## 1. Fixtures we have

All of these run in CI with the simulated rig and a null audio output. None keys a radio.

| Area | Recordings (`samples/`) | Tests |
| --- | --- | --- |
| FT8 | 2 WSJT-X sample slots (one is RTTY Roundup exchanges), 5 `ft8sim` slots (nonstandard, hashed, a-priori) | jt9 golden tests, DecodeCli |
| FT4 | 1 WSJT-X sample slot | jt9 golden test |
| WSPR | 1 WSJT-X 2-minute sample | 21 files, 276 tests: encoder round trip, timing, hop schedule, beacon, wsprnet |
| PSK31 / PSK63 | Synthetic only: `psk31/synthetic-busy-20m` (4 stations, one weak), `psk63/synthetic-two-stations` | PskDemodulator, channel bank (CW carrier in a PSK channel), PSK log mode |
| RTTY | Synthetic only: busy (3 stations at 0/-3/-6 dB), selective fading through ATC, reversed | RttyDemodulator, RttyChannelFinder (two stations closer than two shifts), macros |
| Keyboard contacts | Built in the tests from the modulators | 13 files, 167 tests: contact engine, session, transmitter, transmit safety, Enter key, panel |
| Contests (RU, FD, WW Digi, ARRL Digi) | The FT8 Roundup sample only | 6 files, 41 tests: engine, score, exchange, picker, ADIF |

### Gaps

- **No real PSK or RTTY off-air recording.** Every PSK and RTTY fixture comes from our own modulator, so it can't
  catch a mistake that the modulator and demodulator share. A few minutes of a real 20 m PSK31 segment and a real
  RTTY contest weekend, recorded from the radio (12 kHz mono WAV, with what fldigi read beside it), would close this.
  That needs a radio, so it waits on Tony.
- **No recorded contest weekend for WW Digi, ARRL Digi or Field Day.** The engine and scoring tests use hand-written
  messages. A real FT8 contest slot set with its WSJT-X ALL.TXT would let the parser tests run on live traffic.
- **No fixture for a PSK or RTTY contact with real timing.** The session tests drive the clock by hand, which is
  right for CI, but nothing checks how long an over takes on a real radio with real PTT delay.

## 2. On-air checklist

For a session on the real radio. Each line is something a person checks; none of it is automated. Keep the power low
and use a clear frequency.

**PSK31 / PSK63**
- [ ] Waterfall shows the segment; clicking a trace reads it in the conversation box within a line.
- [ ] Answer a CQ (F2 / Answer). The over goes out once, PTT drops at the end, and fldigi on a second receiver reads it.
- [ ] A two-over contact logs on their 73 with their name and QTH filled in; the logged frequency is dial + offset.
- [ ] Esc during an over drops PTT at once; a second Esc abandons the contact.
- [ ] Watchdog stops a CQ left running.
- [ ] Power reading at the start of PSK is near the band's FT8 level + 5 dB, not 5 W.

**RTTY**
- [ ] Mark and space line up with the radio's RTTY filter; Reverse flips a station sent upside down.
- [ ] CQ, answer, exchange, 73 and log, as for PSK.
- [ ] CR+LF at line ends, no extra blank lines on the other side.
- [ ] SWR stop and ALC readings behave as on FT8.

**WSPR**
- [ ] Receive a full 2-minute slot and see the spots appear on wsprnet.
- [ ] One beacon transmission goes out on the even minute, power goes back afterwards.
- [ ] Band hop follows the schedule and never transmits on a band left unticked.

**Contests**
- [ ] Each contest's exchange goes out as that contest's rules say, and the score matches the contest's own counting.
- [ ] A station already worked in the contest is shown as a dupe.
- [ ] Cabrillo/ADIF export opens in the contest's log checker.

## 3. Keyboard outcome count

New event `keyboard_contact_outcome` (see `docs/usage-schema-2.md`): one count per PSK/RTTY contact when it stops being
under way, with flow (answered their CQ, they answered mine, tail-ender), outcome (logged, abandoned, watchdog,
replaced) and whether any over of mine finished going out. Nothing per character, line or over, and no call, text or
offset. It comes from `KeyboardContactEngine.Ended`, so it is counted where the contact ends, not from button presses.

## 4. Demand (usage counts mirrored to Sentry)

Last 30 days, all users who send usage:

| | FT8 | FT4 | RTTY | PSK31 | PSK63 | WSPR |
| --- | --- | --- | --- | --- | --- | --- |
| Band changes in the mode | 3,606 | 444 | 80 | 68 | 22 | 38 |
| Macros sent | | | 26 | 12 | 1 | |
| Contacts logged | 4,977 | 202 (+535 sent as MFSK by older builds) | 0 | 0 | 0 | |

Over 90 days, no PSK, RTTY or WSPR contact was logged at all, and the only refusal was RTTY `no_audio` (8). Contest
mode was started once in 30 days.

So people try PSK and RTTY (about 4% of band changes) and send macros, but nothing reaches the log. We can't yet tell
whether contacts fail, are abandoned, or are logged somewhere else; the new outcome count will show which once it
ships.

## 5. Suggested order

1. Ship the outcome count and read it after a few weeks. It decides whether PSK/RTTY needs reliability work
   (contacts start but end abandoned or by the watchdog) or usability work (overs never go out).
2. Record one real PSK31 and one real RTTY session from Tony's radio for the fixture set, then run the on-air
   checklist above.
3. Contests come after: one start in 30 days is too little demand to justify more work before the keyboard modes.
