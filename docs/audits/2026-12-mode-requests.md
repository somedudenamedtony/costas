# Requested modes and capabilities (#288), December 2026

Ticket: [#288 Community-requested modes and capabilities discovery](https://github.com/somedudenamedtony/costas/issues/288).
This note collects what has been asked for, weighs each candidate, and proposes go or no-go. These are proposals for the
owner to decide; nothing here is a promise of a mode, and any transmit behaviour needs the owner's approval first.

## 1. Requests collected

Sources checked: every GitHub issue in the repository (all states), the usage counts mirrored to Sentry, and the
earlier internal gap reviews. The feedback form (☰ › Report a problem) goes to the owner's mailbox and was not read
for this note; anything there should be added here.

| Source | Request | Status |
| --- | --- | --- |
| GitHub #246 (Ron VK4JE) | CW decoder for practising sending with a straight key or iambic paddle, side tone from the radio, break-in off | Closed: posted to the wrong project by mistake. The owner said CW strays from the digital focus but might be worth a look. |
| GitHub #259 | Persistent station tracking in a session | Not a mode; closed |
| Internal gap reviews | More slotted modes (Q65, MSK144, FST4/FST4W, JT65); more keyboard modes (CW, Olivia, Contestia, PSK125); RSID; RTTY Roundup in RTTY | Never asked for by a user |

No user has asked for Q65, MSK144, FST4, JT65, Olivia, Contestia, PSK125 or RSID. The one mode request (CW) was
withdrawn.

## 2. How the modes we added are used

Last 30 days, all users who send usage: band changes in FT8 3,606, FT4 444, RTTY 80, PSK31 68, WSPR 38, PSK63 22. PSK
and RTTY macros were sent 39 times. Over 90 days no PSK, RTTY or WSPR contact was logged. (Details in
[the mode validation audit](2026-12-mode-validation.md).)

So the modes added after FT8/FT4 get tried by a few people and then aren't used to complete contacts. Adding more
modes now would add more of the same before we know why.

## 3. Candidates

| Candidate | Use case | Receive only? | Full operating | Maintenance and test scope | Proposal |
| --- | --- | --- | --- | --- | --- |
| **Q65, MSK144, FST4, JT65** (slotted, WSJT family) | 6 m/2 m meteor scatter and EME (Q65, MSK144); LF/MF weak signal (FST4) | Cheap: jt9 already decodes them; needs slot lengths, sub-modes and a decode context per mode | Needs a new encoder per mode, ported and checked against the reference test vectors (rule 3), plus each mode's message sequencing | Medium for receive (one golden recording per mode); large for transmit | **No-go for now.** Revisit on a user request, receive-only first. |
| **CW** | Practising a key (Ron's ask); CW contacts | Decoder only, from the radio's side tone | Keyer over audio + PTT, macros, contests | Large: our own decoder (jt9 doesn't do CW), timing tests across speeds and fists, real recordings | **No-go for now.** The one request was withdrawn. If it comes back, a receive-only practice decoder is a separate, contained piece. |
| **PSK125** | Faster PSK | Small change to the existing PSK demodulator | Same contact flow as PSK31/63 | Small: one more synthetic recording, existing tests | **No-go until PSK31/63 contacts complete** (section 2). |
| **Olivia, Contestia** | Weak-signal keyboard modes | Our own demodulator | Same keyboard flow | Large: new modem, needs RSID to be practical | **No-go.** No requests. |
| **RSID** | Tells the receiver which keyboard mode is coming | Detect and switch | Send at the start of an over | Medium | **No-go** while only PSK and RTTY exist. |
| **RTTY Roundup in RTTY** | RU is RTTY-only for scoring | n/a | Contest exchange in the keyboard flow | Medium; on hold already | **Hold** (existing owner decision). |

## 4. Proposed decisions

1. Add no new modes this cycle. Finish making PSK and RTTY contacts work first: ship the keyboard outcome count (#290)
   and read it.
2. Keep a short list of mode requests in this file. A mode moves to "go" when users ask for it, receive-only first
   where jt9 already decodes it.
3. CW practice decoder: reconsider only if asked again; it is a separate, receive-only feature.
