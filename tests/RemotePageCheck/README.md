# Remote page checks

`check.js` opens the phone and tablet page (`src/Ft8Client.App/Remote/index.html`) in Chromium at phone, phone
landscape and tablet sizes, feeds it the made-up state in `state.js` through a fake WebSocket, and checks what it
shows and what it sends (tabs, badges, the meter warning, Decodes filters and Call, the mode list, the ⋯ menu, HALT TX,
the tablet's side column and full-width tabs). It never talks to a station or a radio.

```
npm i playwright && npx playwright install chromium   # once
node tests/RemotePageCheck/check.js
```

It prints PASS or FAIL per check and exits non-zero on any failure. CI does not run it yet; run it after changing the
page.
