# Automation states and how to stop them (roadmap #284), December 2026

First pass, 2026-12-22, from reading the code on main. This is criterion 1 of epic #284: review the waiting, retry,
cancel and stop states on the desk and on the phone or tablet. Nothing here changes what goes on air, when, or to
whom.

## What runs on its own, and what stops it

| Runs on its own | Desk shows | Desk stops it with | Phone/tablet shows | Phone/tablet stops it with |
|---|---|---|---|---|
| A transmission in progress | ON AIR banner with Halt (Esc) | Halt, Esc | ● On air, HALT TX bar | HALT TX (always on screen) |
| CQ (repeats until answered or the watchdog) | Contact card: CQ running, Stop CQ | Stop CQ, red Abandon (Esc), Halt | "Calling CQ", Stop CQ | Stop CQ (its own command, so a late tap cannot restart it), HALT TX |
| A contact being sequenced (retries each slot) | Contact card progress strip | Abandon; first Esc holds (sends nothing, a late RR73 still logs), second Esc abandons | Contact tile with steps | Abandon, HALT TX |
| Auto-call between contacts | "Auto-call on", Stop auto-call | Stop auto-call, Esc, Halt | "Auto-call on", Stop auto-call | Stop auto-call, HALT TX |
| Call when free (calls a marked busy station once it is free) | The marked row says Cancel; Watching does not fold while a mark is set | Cancel on the row, Halt (clears every mark) | Marked rows | Cancel on the row, HALT TX (clears every mark) |
| PSK/RTTY typed text and macros | ON AIR banner | Halt, Esc | ● On air | HALT TX |
| WSPR beacon | Beacon card | Stop beacon, Halt | WSPR card | Stop beacon, HALT TX |

Guards that stop automation without an operator: the Tx watchdog (capped while a phone has control), the remote's
lost-touch halt ("lost touch with the phone"), a guard refusal (clock, band edge, radio fault) and a transmit fault.
Each says why on the status line or as the phone's fault line.

`Session.HaltAsync` stops all of the above in one go: it ends the contact and CQ, clears Call when free marks,
stops Auto-call and the beacon, and drops PTT. `HoldAsync` (the first Esc) also stops Auto-call.

## Found and fixed

**HALT TX on the phone looked idle while Auto-call or Call when free was about to call.** The bar's busy state
covered only a transmission, CQ or an active contact. Between Auto-call contacts, or while a marked station was still
busy, it shrank to the slim "Radio is receiving only" form. Yet Costas would transmit at the next free slot, and HALT
TX is what stops it. The bar now stays full in those states and says what it will stop ("Stops Auto-call before its
next call"). The station sends `callWhenFreeArmed` in the remote state for this. Tests: `RemotePageHaltTests` (the
page's own `haltState` under node), a `RemoteStateBuilderTests` case, and two browser checks in
`tests/RemotePageCheck/check.js`.

## Checked, no change needed

- Halt and Abandon stay where they are and keep their meaning on both surfaces (criterion 2). The phone's HALT TX
  never needs a profile switch or control first: `RemoteControl.HandleAsync` handles halt and abandon before anything
  else and never refuses them.
- A tap on Stop CQ cannot restart CQ, because it sends `cqStop`, not a toggle.
- Retries are not changed by any of this (criterion 3).

## Not covered yet

- The desk has no single "something will call on its own" line. Each automation shows in its own place (Auto-call
  button, marked rows). The owner prefers no duplicate controls, so none is proposed.
- Keyboard-mode (PSK/RTTY) automatic CQ repeat was not reviewed in this pass.
