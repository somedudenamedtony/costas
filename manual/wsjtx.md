# Moving from WSJT-X

Costas can read what you already set up in WSJT-X, so you do not have to type it in again. It only ever reads
WSJT-X's files: nothing in WSJT-X changes, and you can keep using both.

## Copy your settings in the setup guide

When WSJT-X is installed on the same computer, the first step of the setup guide (☰ › Station setup) shows a
**Copy your settings from WSJT-X** card. It lists each WSJT-X configuration it found. If you start WSJT-X with
`--rig-name` (for example one copy per radio), each of those shows too, as *WSJT-X - IC-9700, configuration Default*.

Press **Copy** next to the one you want. Costas fills in:

| From WSJT-X | Into Costas |
| --- | --- |
| My Call, My Grid | Callsign, Grid |
| Rig | Manufacturer and Model. WSJT-X and Costas use the same Hamlib radio list, so the names match. *DX Lab Suite Commander* becomes Costas's own Commander entry. *None* with VOX keying becomes **audio and VOX only** |
| Serial Port, Baud Rate | Port and Speed. A network radio or program (NET rigctl, FLRig, Commander) takes the Network Server address instead |
| PTT Method and PTT Port | Transmit (PTT) and PTT port |
| Handshake, Data Bits, Stop Bits, Force Control Lines | **Hamlib settings** (`serial_handshake=Hardware`, `data_bits=8`, `dtr_state=ON` and so on), only when WSJT-X has them away from the default. Anything you already typed in Hamlib settings is kept |
| Soundcard Input and Output | The Audio step's devices, found by name |

A line under the card says what was copied and what was not. Nothing is saved until you finish the guide, so go
through each step, use **Find my radio** and the transmit test as usual, and change anything that is wrong.

What is not copied:

- **Ham Radio Deluxe and OmniRig.** Costas cannot use them; choose your radio on the Radio step.
- **No CAT with RTS or DTR keying.** Costas keys a radio with no CAT control by VOX. Choose your radio on the
  Radio step to key it with RTS or DTR.
- **A sound card that is not plugged in, or a name Costas does not recognise.** Choose it on the Audio step. Older
  WSJT-X versions on Windows keep only the first 31 characters of a sound card's name; Costas still finds the card
  when only one name starts that way.
- **A speed Costas does not offer** (for example 1200 baud). Costas then finds the speed itself.

## Bring in your log and decodes

On the Log page, **From WSJT-X…** opens **Move in from WSJT-X**. It lists each WSJT-X it found with the size of its
log (`wsjtx_log.adi`) and decodes (`ALL.TXT`, and the yearly or monthly files if you had WSJT-X split it). Tick the
ones you want, choose **Log**, **Decodes** or both, and press **Move in**.

- **Log.** Contacts go into your Costas log with the same duplicate rule as **Import ADIF**, so a contact you
  already have is merged, not added twice. Contacts brought in from WSJT-X are **never uploaded**: not to LoTW (even
  with automatic uploads on), QRZ, eQSL, Club Log or any other logger. If you delete one, moving in again does not
  bring it back.
- **Decodes.** FT8 and FT4 lines from `ALL.TXT` go into your receive history, which the Awards page and *When to
  look* use. They are kept beside Costas's own decodes, in `journal\decodes-<year>-<month>-wsjtx.txt` in the
  [data folder](install.md). Lines for other modes (JT65, Q65, MSK144 and so on) and lines in the layout older WSJT-X
  versions wrote are counted and left out, never guessed at; a file Costas could not read at all is named as not
  supported. `ALL_WSPR.TXT` is not read.

It runs in the background, so you can keep operating. A large `ALL.TXT` (a gigabyte or more) takes a few minutes and
needs about as much free disk space again. **Stop**, or closing the window, keeps what is done; **Move in** later
carries on where it stopped. Moving in again at any time brings in only what WSJT-X added since.

## Where Costas looks

| | Settings file | Log and ALL.TXT |
| --- | --- | --- |
| Windows | `%LOCALAPPDATA%\WSJT-X.ini` | `%LOCALAPPDATA%\WSJT-X\` |
| Linux | `~/.config/WSJT-X.ini` | `~/.local/share/WSJT-X/` |

A copy started with `--rig-name IC-9700` uses `WSJT-X - IC-9700.ini` and `WSJT-X - IC-9700\` instead.
