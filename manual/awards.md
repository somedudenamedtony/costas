# Awards and when to look

Press **Awards** in the top bar or ++ctrl+5++.

The Awards view shows how far your log is towards the common awards, and which countries you still need, with a note
on when you actually hear each one. Everything comes from your own log and your own decodes; nothing is looked up
online.

![The Awards view](images/awards.png)

## Award progress

The **Awards** menu at the top picks the awards: **ARRL and CQ** (the default: DXCC, WAS, WAZ and VUCC) or
**QRZ.com** (QRZ's own awards, see [QRZ.com awards](#qrzcom-awards) below).

The **Count** menu at the top picks which contacts count: **All digital** (the default: FT8, FT4, PSK, RTTY and other
data modes, as ARRL's DXCC Digital award counts them), **All modes** (phone and CW too), or a single mode.

The left side has a card for each award:

| Card | What it counts |
| --- | --- |
| **DXCC** | Countries (DXCC entities) on any band. The award needs 100 confirmed |
| **WAS** | The 50 US states. Alaska and Hawaii count, though they are separate DXCC countries. A contact counts for a state only when the state is in your log (callsign lookups and most ADIF files fill it in) |
| **WAZ** | The 40 CQ zones. The zone comes from the station's callsign prefix, so a station operating away from home can be counted in the wrong zone |
| **VUCC** | Grid squares (the first four characters) on 6 m. The award needs 100 confirmed |

Each card shows how many you have **worked** (at least one contact) and **confirmed**. The bar shows confirmed towards
the award, with worked shown faintly behind it. The WAS and WAZ cards also list what is still needed and what is
worked but not confirmed yet; hold the pointer over the list of zones to see which countries are in each.

**Confirmed** means the contact is marked confirmed in your log, for example by a QRZ logbook confirmation or a
confirmed contact in an imported ADIF file.

Your **Confirmed by** setting decides which confirmations count here: with LoTW only, a QRZ, eQSL or card
confirmation does not.

### DXCC by band

Under the cards, a table gives worked and confirmed countries on each band you have used, and always on 80, 40, 20,
15 and 10 m, the five bands of **5-band DXCC**. The line above the table says how many of those five bands have 100
countries confirmed.

## QRZ.com awards

Choose **QRZ.com** in the **Awards** menu to see your progress towards every award on
[QRZ's awards page](https://www.qrz.com/page/qrz-operating-awards). The awards are free and you apply for them on
QRZ.com, from the Awards section of your QRZ Logbook; Costas only shows how far you are.

QRZ credits only contacts that its own logbook confirms: both stations logged the contact on QRZ, or LoTW confirmed it
and you imported your LoTW confirmations into your QRZ Logbook (free on QRZ). So on these cards **confirmed** means
confirmed in your QRZ Logbook or by LoTW. eQSL and paper-card confirmations do not count, and the Confirmed by setting
does not apply.

!!! note "QRZ confirmations need QRZ logbook sync"
    Costas learns which contacts QRZ has confirmed only through [QRZ logbook sync](settings.md#qrz), and QRZ allows that
    only with a paid QRZ subscription. Without one, the cards count your LoTW confirmations, which QRZ also credits
    once you import them there. A note above the cards says which case you are in.

| Card | What it counts |
| --- | --- |
| **DX World Award** | 100 DXCC countries, any band. QRZ also accepts deleted countries; they are not in Costas's country file, so they are not counted |
| **Grid Squared Award** | 100 grid squares (the first four characters), any band |
| **United States Award** | The 50 US states. A contact with the District of Columbia counts as Maryland; Alaska and Hawaii count with no state logged |
| **United States Counties Award** | 100 US counties, with endorsements at 250, 500, 1000, 1500, 2000, 2500 and 3000. FT8 does not send counties, so they come from your log (QRZ fills them in, and they arrive with QRZ logbook sync or an ADIF file that has a county). The card says how many US contacts have none |
| **World Continents Award** | One contact on each of the six continents (not Antarctica) |
| **Master of Radio Communications** | One award per continent: Africa 76, Asia 54, Europe 66, North America 49, Oceania 60, South America 30 credits. A credit is one country of that continent on one band. The card also shows the UN HQ (4U1UN) and ITU HQ (4U1ITU) bonus contacts |
| **30 Years of QRZ** | 30 contacts confirmed in both stations' QRZ Logbooks. LoTW confirmations do not count for this one |
| **World Radio Friendship Award** | 25 contacts confirmed in both stations' QRZ Logbooks. LoTW confirmations do not count for this one |
| **12 Days of QRZ** | Confirmed contacts on 12 different UTC days between 1 December and the end of February. The card shows the season running now, or the last one |
| **250th Anniversary of the United States** | 250 stations in the US, Alaska, Hawaii, Puerto Rico, the US Virgin Islands, Guam or American Samoa worked during 2026, each station once per band. Shown until the end of 2027 |

QRZ's rules also ask that all contacts for an award be made from one place (within 50 miles, in one country). Costas
counts every contact in your log for the station callsign in use, so check this yourself if you have operated from
somewhere else. The **Count** menu works here too: QRZ issues each award for all modes, with mode endorsements, so
choose **All modes** to see the main award.

## DXpeditions on the air

Under the award cards, **DXpeditions on the air** lists the DX operations announced on NG3K's list whose dates
include today, with how many days are left. The ones you are decoding right now come first (*Heard now: H44MS on
20 m, -12 dB*), then the countries you have not worked yet, marked **New DXCC**. *digital* means the announcement mentions FT8, FT4 or digital modes. Hover a row for the QSL route
and the announcement's notes (operators, bands and modes: not every operation runs FT8). **Starting in the next two
weeks** lists what is coming. On the Operate screen, a station that is one of these shows *DXpedition* and its
country under **Why**. The calls come from the announcement: the listed call, a portable call with it (3B9/M0CFW),
or a call the notes say the team signs. Turn the list off in **Settings › Who to call**.

## Spotted on the DX cluster

With [DX cluster spots](settings.md#who-to-call) turned on, **Spotted on the DX cluster** lists stations that someone
on the cluster spotted in the last 30 minutes and that you need: a country not in your log (**New DXCC**) or not in it
on that band (**New DXCC 15 m**). New countries come first, then the newest. Only spots for the mode you are in count:
Costas goes by the mode the spot's comment names (FT8, FT4, PSK31, RTTY, or another such as CW or SSB), and when it
names none, by whether the frequency is near that mode's usual frequency on the band. RTTY spots have to say RTTY.

![Spotted on the DX cluster](images/awards-cluster.png)

Each row gives the frequency, how long ago, the band, who spotted it and their comment. **Go to 15 m** changes band
(and nothing else) when you click it; it is not shown for a spot on the band you are on, and it does nothing while you
are transmitting. Spots never change Next in line, who is called or the radio's frequency on their own.

## An award's details

Click a card to see that award's details on the right; the card you picked has an accent border. When the view
opens the first card (DXCC, or DX World for the QRZ.com awards) is picked.

For **DXCC** and QRZ's **DX World Award** the right side lists the countries still needed, with when to look for each
(below). For the other awards it lists the award's own items: states for WAS and United States, zones for WAZ,
continents for World Continents, grid squares for VUCC and Grid Squared, counties, UTC days for 12 Days of QRZ, and
contacts for 30 Years of QRZ, World Radio Friendship and the 250th Anniversary award. The **Show** menu picks what is
listed:

- **Still needed**: what you have not worked yet (only for awards with a fixed list: WAS, WAZ, United States, World
  Continents and Master of Radio Communications).
- **Worked, not confirmed**: what waits on a confirmation. For 30 Years of QRZ and World Radio Friendship this means
  not confirmed in the QRZ Logbook.
- **Confirmed**: what already counts.
- **Everything**: all of these, still needed first.

A card opens on the first of these that has something in it, so WAS with every state worked opens on the states
still waiting for a confirmation.

The line above the list counts each of these. For **Master of Radio Communications** each country is listed with its
continent; a country you have not worked has when to look, and a worked one says which bands are confirmed and which
still wait. A very long list (counties, contacts) shows its first 500 rows and says so.

## Countries still needed

With DXCC picked the right side lists every country you have not worked yet. Choose a band to see the countries you
still need on that band, and tick **Include worked but not confirmed** to add the ones you are waiting on a
confirmation for. With DX World picked the list is the countries QRZ still needs, on any band.

## When to look

Next to each country is a note from your own receive history: every decode Costas has written to the
[decode journal](log.md#decode-journal-and-saved-audio). For example:

- "Heard 6 times, always on 20 m between 13:00 and 15:00 UTC, last heard 3 Oct."
- "Heard 14 times, mostly on 20 m, usually 13:00–15:00 UTC, last heard yesterday."
- "Not heard in your decodes yet."

Costas can only hear a band while you are on it, so once it has a record of when you listened it adds a second
sentence that compares the two, for the band and hours the country is heard most:

- "Heard on 20 m on 6 of the 9 days you listened there between 13:00 and 15:00 UTC."
- "You have not listened on 20 m between 13:00 and 15:00 UTC since 8 Dec, so Costas cannot tell whether it is heard there."

Costas starts recording which band you listen on, hour by hour, when you update to this version, so the second
sentence counts only days since then. Replayed recordings are not counted. The record is kept for two years.

A **time** is an hour in which you decoded at least one station from that country on one band, so a station calling
CQ for half an hour counts once. Times are UTC. The countries you hear most often come first in the list, because those
are the ones you have a real chance of working from your station.

The same note appears in a station's details on the Operate view, for that station's country.

Costas reads the journal in the background when it starts, and again when you open the Awards view or a station's
details if it was last read more than ten minutes ago. A line under the list says how many decodes the notes come
from. With a large journal the first read can take a few seconds; the list fills in when it is done.
