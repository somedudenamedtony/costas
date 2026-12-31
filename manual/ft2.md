# FT2

!!! note "New"
    FT2 is new in this release. Receiving has been checked against real FT2 recordings, and transmitting against
    simulated stations; it has not yet been tried on the air from Costas. Keep **Halt Tx** (Esc) in reach for your
    first contacts.

FT2 is a fast relative of FT4: the same messages and the same contact steps, sent twice as fast. A transmission
lasts 2.5 seconds and slots are 3.75 seconds long, so there are 16 a minute and a whole contact can be over in about
15 seconds. The price is sensitivity: FT2 needs signals roughly 3 dB stronger than FT4 (about 6 dB stronger than FT8),
and each signal is about 175 Hz wide.

Pick **FT2** in the **Mode** menu. Costas tunes the radio to the band's FT2 frequency (14.084 MHz on 20 m), and the
Operate screen works as it does in FT4: the station list, Next in line, Call, Call CQ, Auto-call, the waterfall and
the log are all the same.

## Frequencies

| Band | Dial (MHz) | Band | Dial (MHz) |
| --- | --- | --- | --- |
| 160 m | 1.843 | 17 m | 18.108 |
| 80 m | 3.568 | 15 m | 21.144 |
| 60 m | 5.360 | 12 m | 24.923 |
| 40 m | 7.062 | 10 m | 28.184 |
| 30 m | 10.144 | 6 m | 50.316 |
| 20 m | 14.084 | | |

These are the frequencies FT2 activity uses today; FT2 is not yet in the IARU band plans, so they may change.

FT2 stations spread out wider than FT8 and FT4 ones, so Costas decodes FT2 up to 4 kHz on the audio scale (FT8 and
FT4 stop at 3 kHz). You only hear that far if your radio's receive filter passes it.

## Timing

FT2's slots are short, so its timing is tighter than FT8's and FT4's:

- Your transmission starts 0.3 seconds into the slot.
- Your clock must be within **0.5 seconds**; past that Costas refuses to transmit in FT2 (FT8 and FT4 keep the **Clock limit**
  in Settings › Transmitting). Keep **Clock correction** on.
- A click on **Call** or **Call CQ** after your slot has started still goes out in that slot if it is no more than
  about half a second late. The message keeps its place in the slot and the part already past (at most 0.75 seconds)
  is left out, which in tests still decoded about as well as a whole message. Later than that, it waits for your next
  slot. The **Late start for a click** setting applies, held to at most 0.55 seconds in FT2.
- An automatic reply to a decode that came in late is handled the same way.

## What is different from FT4

- There is no Fox and Hound in FT2: every station is called the ordinary way.
- The RBN has no FT2 skimmers, so Reach shows only PSK Reporter's reports for FT2.
- Contacts are logged as mode **MFSK**, submode **FT2**, as the ADIF standard lists it. The Log's **Mode** filter has an
  FT2 choice, and worked-before counts FT2 as its own mode, as it does FT4. Whether LoTW accepts FT2 uploads has not
  been checked yet.
- Programs that read Costas's WSJT-X UDP feed (loggers, GridTracker) see FT2 decodes with the mode character `*`.
