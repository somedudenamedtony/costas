Costas for Mac (preview)
========================

Costas receives and transmits FT8, FT4, PSK31, PSK63, RTTY and WSPR on Apple Silicon Macs (M1 and later) running
macOS 12 or newer. This is a preview: it has not yet been used with a real radio on a Mac. Run the transmit test in
Setup on your first contacts and watch the radio's ALC and power.

To install, drag Costas into Applications. Costas is not signed with an Apple Developer ID yet, so the first time:

  1. Open Costas from Applications. macOS says it cannot check it for malicious software. Click Done.
  2. Open System Settings › Privacy & Security, scroll down to "Costas was blocked", click Open Anyway and confirm
     with your password.

macOS asks once whether Costas may use the microphone: say Allow, because your radio's USB sound card counts as one.
It may ask again after Costas updates, and it may ask whether the new copy may read your saved QRZ key in the
keychain (click Always Allow).

jt9 (WSJT-X 3.0.1), Hamlib and PortAudio come inside Costas; nothing else needs installing. Your radio's CAT cable
appears as /dev/cu.<something>. Many radios (Icom, Yaesu FTDX/FT-710 and others) use a Silicon Labs CP210x USB
serial chip, which current macOS versions handle without a separate driver.

The manual: https://somedudenamedtony.github.io/costas/
