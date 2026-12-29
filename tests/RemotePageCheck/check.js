// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.

// Behaviour checks for the remote page (src/Ft8Client.App/Remote/index.html) in a real browser: the page is driven with
// a fake WebSocket that feeds it state.js and records what it sends. Run with `node tests/RemotePageCheck/check.js`
// where Playwright and its Chromium are installed (npm i playwright; npx playwright install chromium).
// Nothing here talks to a station or a radio.

const { chromium } = require('playwright');
const path = require('path');
const html = path.resolve(__dirname, '..', '..', 'src', 'Ft8Client.App', 'Remote', 'index.html');
let fails = 0;
const ok = (c, m) => { console.log((c ? 'PASS ' : 'FAIL ') + m); if (!c) fails++; };
async function page(b, w, h, tab, mutate) {
  const p = await b.newPage({ viewport: { width: w, height: h } });
  const errs = []; p.on('pageerror', e => errs.push(e.message));
  await p.addInitScript(`localStorage.setItem("costas-remote-tab", ${JSON.stringify(tab)}); localStorage.setItem("costas-remote-token","t");`);
  await p.addInitScript({ path: __dirname + '/state.js' });
  await p.addInitScript(`(${mutate || (() => {})})();`);
  await p.addInitScript(() => {
    window.SENT = [];
    window.WebSocket = class { constructor(){ this.readyState=1; window.SOCK=this; setTimeout(()=>{ this.onopen&&this.onopen(); window.push(window.MOCK); },30);} send(m){ window.SENT.push(JSON.parse(m)); } close(){} };
    window.WebSocket.OPEN = 1;
    window.push = st => window.SOCK.onmessage({ data: JSON.stringify({ type: "state", state: st }) });
  });
  await p.goto('file://' + html);
  await p.waitForTimeout(250);
  p.errs = errs;
  return p;
}
const sent = p => p.evaluate(() => window.SENT.filter(m => m.type !== 'ping' && m.type !== 'hello' && m.type !== 'radioView'));
(async () => {
  const b = await chromium.launch();
  // Phone: badge on Operate while another tab is open; gone on Operate and when no callers.
  let p = await page(b, 393, 852, 'decodes');
  ok(await p.getAttribute('#tabs [data-tab=operate]', 'data-badge') === '1', 'phone: Operate tab shows 1 caller from Decodes');
  await p.click('#tabs [data-tab=operate]');
  ok(await p.getAttribute('#tabs [data-tab=operate]', 'data-badge') === null, 'phone: badge goes on the Operate tab');
  await p.click('#tabs [data-tab=log]');
  await p.evaluate(() => { const s = structuredClone(MOCK); s.callers = []; push(s); });
  ok(await p.getAttribute('#tabs [data-tab=operate]', 'data-badge') === null, 'phone: no badge with no callers');
  // Meter banner: one line, ✕ hides it, a different warning shows again, hidden on the Radio tab.
  await p.click('#tabs [data-tab=operate]');
  const txt = await p.textContent('#meterText');
  ok(txt === MOCKTIP(), 'meter banner is the tip once: ' + txt);
  await p.click('#meterX');
  ok(await p.isHidden('#meter'), '✕ hides the meter warning');
  await p.evaluate(() => push(MOCK));
  ok(await p.isHidden('#meter'), 'same warning stays dismissed on the next state');
  await p.evaluate(() => { const s = structuredClone(MOCK); s.meter = "SWR 3.1"; s.meterTip = "SWR 3.1 on the last transmission: check the antenna."; s.meterCritical = true; push(s); });
  ok(await p.isVisible('#meter'), 'a new warning shows again');
  await p.evaluate(() => { const s = structuredClone(MOCK); s.meter = "ALC 80%"; s.meterTip = ""; push(s); });
  ok(await p.textContent('#meterText') === 'Last transmission: ALC 80%.', 'no tip: the reading alone');
  await p.click('#tabs [data-tab=radio]');
  ok(await p.isHidden('#meter'), 'meter banner hidden on the Radio tab');
  // Decodes: chips filter, counts, Call sends call, a line opens details.
  await p.click('#tabs [data-tab=decodes]');
  await p.evaluate(() => push(MOCK));
  ok((await p.$$('#decodes .dec')).length === 7, 'All shows 7 lines');
  ok((await p.$$('#decodes .dslot')).length === 2, 'two slot headings');
  ok((await p.textContent('#decodes .dslot')).startsWith('21:58:45 UTC · 4 lines'), 'slot heading formats the time');
  await p.click('#decodes .chips button:has-text("New for me")');
  ok((await p.$$('#decodes .dec')).length === 2, 'New for me shows 2 lines');
  await p.click('#decodes .chips button:has-text("To or from me")');
  ok((await p.$$('#decodes .dec')).length === 2, 'To or from me shows 2 lines');
  await p.click('#decodes .chips button:has-text("CQ")');
  ok((await p.$$('#decodes .dec')).length === 4, 'CQ shows 4 lines');
  ok(await p.evaluate(() => localStorage.getItem('costas-remote-decodes')) === 'cq', 'filter remembered');
  await p.evaluate(() => window.SENT.length = 0);
  await p.click('#decodes .dec >> nth=0 >> button.dcall');
  let s = await sent(p);
  ok(s.length === 1 && s[0].type === 'call' && s[0].call === 'ZL2AB', 'Call on a CQ line calls its sender only: ' + JSON.stringify(s));
  await p.evaluate(() => window.SENT.length = 0);
  await p.click('#decodes .dec >> nth=0 >> .msgt');
  s = await sent(p);
  ok(s.length === 1 && s[0].type === 'show' && s[0].call === 'ZL2AB', 'tapping the line opens details');
  await p.evaluate(() => { const st = structuredClone(MOCK); st.radioOk = false; push(st); });
  ok(await p.isDisabled('#decodes .dec >> nth=0 >> button.dcall'), 'Call disabled with the radio down');
  await p.evaluate(() => { const st = structuredClone(MOCK); st.macros = [{key:1,caption:"F1 CQ",text:"CQ",next:false}]; st.slotLengthMs = 0; st.decodes = [{utc:"21:58:45",db:"-5",dt:"",hz:"1500",message:"CQ CQ DE VE7XYZ",country:"Canada",kind:"cq",sender:"VE7XYZ"},{utc:"21:58:12",db:"-5",dt:"",hz:"1500",message:"VE7XYZ K",country:"Canada",kind:"",sender:"VE7XYZ"}]; push(st); });
  await p.click('#decodes .chips button:has-text("All")');
  ok((await p.$$('#decodes button.dcall')).length === 0, 'no Call buttons in PSK/RTTY');
  ok((await p.$$('#decodes .dslot')).length === 1 && (await p.textContent('#decodes .dslot')).startsWith('21:58 UTC · 2 lines'), 'keyboard lines grouped by minute');
  await p.evaluate(() => { const st = structuredClone(MOCK); st.decodes = []; push(st); });
  ok((await p.textContent('#decodes')).includes('Nothing decoded yet.'), 'empty decodes says so');
  // Modes from the station; tapping one sends band with that mode.
  await p.evaluate(() => push(MOCK));
  await p.click('#freq');
  const modes = await p.$$eval('#tune .grid >> nth=0 >> button', bs => bs.map(x => x.textContent));
  ok(JSON.stringify(modes) === JSON.stringify(["FT8","FT4","PSK31","PSK63","RTTY","WSPR"]), 'mode list from the station: ' + modes);
  await p.evaluate(() => { window.SENT.length = 0; window.confirm = () => true; });
  await p.click('#tune button:has-text("RTTY")');
  s = await sent(p);
  ok(s.length === 1 && s[0].type === 'band' && s[0].mode === 'RTTY' && s[0].band === '20m', 'RTTY sends a band change with the mode: ' + JSON.stringify(s));
  await p.evaluate(() => { window.SENT.length = 0; window.confirm = () => false; });
  await p.click('#tune button:has-text("PSK31")');
  ok((await sent(p)).length === 0, 'refusing the confirm sends nothing');
  await p.evaluate(() => { const st = structuredClone(MOCK); delete st.modes; push(st); });
  const old = await p.$$eval('#tune .grid >> nth=0 >> button', bs => bs.map(x => x.textContent));
  ok(JSON.stringify(old) === JSON.stringify(["FT8","FT4","WSPR"]), 'an older station without modes keeps FT8/FT4/WSPR');
  await p.click('#tune button:has-text("Close")');
  // More sheet
  await p.click('#moreBtn');
  ok(await p.isVisible('#awakeSeg'), 'the ⋯ sheet shows Keep screen on');
  await p.click('#awakeSeg button:has-text("Never")');
  ok(await p.evaluate(() => localStorage.getItem('costas-remote-awake')) === 'off', 'Keep screen on still saves');
  await p.click('#moreClose');
  ok(await p.isHidden('#moreShade'), 'Close shuts the sheet');
  // HALT idle slim
  await p.evaluate(() => { const st = structuredClone(MOCK); st.contact = null; push(st); });
  ok(await p.evaluate(() => document.getElementById('halt').classList.contains('idle')), 'HALT idle while nothing is on');
  const hIdle = await p.evaluate(() => document.getElementById('halt').offsetHeight);
  await p.evaluate(() => { const st = structuredClone(MOCK); st.callingCq = true; st.contact = null; push(st); });
  const hBusy = await p.evaluate(() => document.getElementById('halt').offsetHeight);
  ok(hIdle < hBusy && hIdle >= 36, `HALT slim when idle (${hIdle}px) and full when CQ runs (${hBusy}px)`);
  await p.evaluate(() => { const st = structuredClone(MOCK); st.contact = null; st.autoCall = true; push(st); });
  ok(!(await p.evaluate(() => document.getElementById('halt').classList.contains('idle'))), 'HALT full while Auto-call waits for its next call');
  ok((await p.textContent('#halt span')).startsWith('Stops Auto-call'), 'HALT says it stops Auto-call');
  await p.evaluate(() => window.SENT.length = 0);
  await p.click('#halt');
  ok((await sent(p)).some(m => m.type === 'halt'), 'HALT still sends halt');
  ok(p.errs.length === 0, 'no page errors (phone): ' + p.errs.join('; '));
  await p.close();

  // Wide tablet: Decodes keeps contact + callers beside; idle → full width; Radio full width; tiles move back on narrowing.
  p = await page(b, 1133, 744, 'decodes');
  ok(await p.isVisible('#glance #tContact') && await p.isVisible('#glance #tCallers'), 'tablet Decodes shows contact and callers');
  ok(!(await p.evaluate(() => document.getElementById('board').classList.contains('solo'))), 'two columns while busy');
  ok(await p.getAttribute('#tabs [data-tab=operate]', 'data-badge') === null, 'no badge on tablet Decodes (callers in view)');
  await p.evaluate(() => window.SENT.length = 0);
  await p.click('#glance button:has-text("Abandon")');
  ok((await sent(p)).some(m => m.type === 'abandon'), 'Abandon works from the side tile');
  await p.evaluate(() => { const st = structuredClone(MOCK); st.contact = null; push(st); });
  ok(await p.isHidden('#glance #tContact') && await p.isVisible('#glance #tCallers'), 'idle with a caller: only Calling you');
  await p.evaluate(() => { const st = structuredClone(MOCK); st.contact = null; st.callers = []; push(st); });
  ok(await p.evaluate(() => document.getElementById('board').classList.contains('solo')), 'idle, no callers: Decodes full width');
  const dw = await p.evaluate(() => document.getElementById('decodes').offsetWidth);
  ok(dw > 1000, 'decodes card is full width: ' + dw);
  await p.evaluate(() => { const st = structuredClone(MOCK); st.contact = null; st.callers = []; st.callingCq = true; push(st); });
  ok(await p.isVisible('#glance #tContact'), 'calling CQ brings the contact tile back');
  await p.click('#tabs [data-tab=radio]');
  ok(await p.evaluate(() => document.getElementById('board').classList.contains('solo')), 'Radio tab full width');
  ok(await p.evaluate(() => document.getElementById('radio').offsetWidth) > 1000, 'radio full width');
  ok(await p.getAttribute('#tabs [data-tab=operate]', 'data-badge') === null, 'no badge, no callers');
  await p.click('#tabs [data-tab=operate]');
  ok(!(await p.evaluate(() => document.getElementById('board').classList.contains('solo'))), 'Operate keeps two columns');
  ok(await p.isHidden('#glance'), 'glance hidden on Operate');
  await p.setViewportSize({ width: 393, height: 852 });
  await p.waitForTimeout(150);
  ok(await p.evaluate(() => document.getElementById('tContact').parentElement.id === 'dash' && document.getElementById('dash').firstElementChild.id === 'tContact' && document.getElementById('tCallers').previousElementSibling.id === 'tContact'), 'turning to phone puts the tiles back in the dashboard in order');
  ok(await p.isVisible('#tContact') , 'phone dashboard shows the contact tile');
  await p.setViewportSize({ width: 1133, height: 744 });
  await p.waitForTimeout(150);
  ok(await p.evaluate(() => document.getElementById('tContact').parentElement.id === 'glance'), 'and back to the side column on a tablet');
  ok(p.errs.length === 0, 'no page errors (tablet): ' + p.errs.join('; '));
  await p.close();

  // Portrait tablet: glance above the list.
  p = await page(b, 820, 1180, 'decodes');
  const order = await p.evaluate(() => document.getElementById('glance').getBoundingClientRect().top < document.getElementById('decodes').getBoundingClientRect().top);
  ok(order, 'portrait tablet: contact above the decodes');
  await p.close();

  // iPad mini upright (744 px) and sideways, a 760 px tablet: Next in line, Repeats and Watching all on Operate, and the
  // table columns size to their contents: nothing cut off, cells don't overlap, every row lines up under its heading.
  for (const [w, h] of [[744, 1133], [760, 1024], [820, 1180], [1133, 744]]) {
    p = await page(b, w, h, 'operate');
    const where = w + 'x' + h;
    for (const id of ['line', 'repeats', 'watching'])
      ok(await p.isVisible('#' + id + ' .trow'), where + ': ' + id + ' shows as a table on Operate');
    const bad = await p.evaluate(() => {
      const out = [];
      document.querySelectorAll('.tgrid').forEach(g => {
        const head = [...g.querySelector('.thead').children].map(c => Math.round(c.getBoundingClientRect().left));
        g.querySelectorAll('.trow').forEach(r => {
          const cells = [...r.children];
          cells.forEach((c, i) => {
            const b = c.getBoundingClientRect();
            if (Math.abs(Math.round(b.left) - head[i]) > 1) out.push(r.textContent + ' col ' + i + ' not under its heading');
            if (c.scrollWidth > c.clientWidth + 1) out.push(c.textContent + ' cut off');
            [...c.querySelectorAll('*')].forEach(k => { if (k.getBoundingClientRect().right > (cells[i + 1] ? cells[i + 1].getBoundingClientRect().left : 1e9) + 1) out.push(k.textContent + ' runs into the next column'); });
          });
          if (r.getBoundingClientRect().right > g.getBoundingClientRect().right + 1) out.push(r.textContent + ' wider than the card');
        });
      });
      return out;
    });
    ok(bad.length === 0, where + ': table cells fit their columns ' + bad.join('; '));
    const clipped = await p.evaluate(() => [...document.querySelectorAll('.trow > *')].filter(c => c.offsetParent && c.scrollWidth > c.clientWidth + 1).map(c => c.textContent));
    ok(clipped.length === 0, where + ': no table text cut off ' + clipped.join('; '));
    const worked = await p.evaluate(() => [...document.querySelectorAll('#line .trow, #repeats .trow')].map(r => r.children[6].innerText.replace(/\s+/g, ' ')));
    ok(worked.includes('2025-03-02 · 20 m') && worked.includes('2026-12-01 · 20 m'), where + ': Last worked shows the whole date and band: ' + worked.join(' | '));
    ok(p.errs.length === 0, where + ': no page errors ' + p.errs.join('; '));
    await p.close();
  }

  // Tablet landscape: the contact card turns red while transmitting, and back when it stops.
  p = await page(b, 1133, 744, 'operate');
  ok(!(await p.getAttribute('#contactCard', 'class')).includes('tx'), 'tablet contact card not red while receiving');
  await p.evaluate(() => { const s = structuredClone(MOCK); s.transmitting = true; s.onAir = "JA1XYZ W7LIT R-09"; push(s); });
  const bg = await p.evaluate(() => getComputedStyle(document.getElementById('contactCard')).backgroundColor);
  const red = await p.evaluate(() => { const d = document.createElement('div'); d.style.background = 'var(--red)'; document.body.append(d); const c = getComputedStyle(d).backgroundColor; d.remove(); return c; });
  ok(bg === red, 'tablet contact card red while transmitting: ' + bg);
  await p.evaluate(() => push(MOCK));
  ok(!(await p.getAttribute('#contactCard', 'class')).includes('tx'), 'and back when transmitting stops');
  await p.close();

  // Phone landscape: compact top bar.
  p = await page(b, 852, 393, 'operate');
  const th = await p.evaluate(() => document.querySelector('.top').offsetHeight);
  ok(th <= 100, 'landscape phone top bar ' + th + 'px');
  await p.close();

  // Watching (issue #342): Call beside Call when free sends call; no Call button when the station sends none.
  for (const [w, h, name] of [[393, 852, 'phone'], [1133, 744, 'tablet']]) {
    p = await page(b, w, h, 'stations');
    const row = '#watching .acts2';
    ok((await p.$$eval(row + ' button:not(.pin)', bs => bs.map(x => x.textContent))).join('|') === 'Call|Call when free',
      name + ': Watching row has Call and Call when free');
    await p.evaluate(() => window.SENT.length = 0);
    await p.click(row + ' button:text-is("Call")');
    let ws = await sent(p);
    ok(ws.length === 1 && ws[0].type === 'call' && ws[0].call === '3Y0K', name + ': Watching Call sends call: ' + JSON.stringify(ws));
    await p.evaluate(() => { const st = structuredClone(MOCK); st.watching[0].button = ""; push(st); });
    ok((await p.$$eval(row + ' button:not(.pin)', bs => bs.map(x => x.textContent))).join('|') === 'Call when free',
      name + ': setting off leaves only Call when free');
    await p.evaluate(() => { const st = structuredClone(MOCK); st.radioOk = false; push(st); });
    ok(await p.isDisabled(row + ' button:text-is("Call")'), name + ': Watching Call disabled with the radio down');
    ok(p.errs.length === 0, name + ': no page errors: ' + p.errs.join('; '));
    await p.close();
  }
  await b.close();
  console.log(fails ? fails + ' FAILED' : 'ALL PASSED');
  process.exitCode = fails ? 1 : 0;
})();
function MOCKTIP(){ return "ALC 80% on the last transmission: the audio is overdriving the radio. Costas lowered its audio level to -30.0 dB for the next transmission."; }
