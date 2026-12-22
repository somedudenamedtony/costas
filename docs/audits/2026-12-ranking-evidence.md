# Station ranking evidence (roadmap #283), December 2026

First pass, 2026-12-22. Source: `recommendation_outcome` from the Sentry mirror of the usage events, last 14 days
(builds v0.1.1143 and later, so about four days of data). One event is one finished attempt that came from Next in
line (`ranked`), Auto-call (`autocall`) or Call when free. It carries the station's coarse position in Next in line
(first, 2-5, 6+), its hears-you state when called, need (needed or worked), mode, and whether the contact reached
"log requested". No calls, exact ranks, SNRs or reports are sent. Counts pool all installs, so a few busy stations
weigh heavily.

Success below means **log requested / attempts** (the measure defined in
[the outcome baseline](2026-12-contact-outcome-baseline.md)).

## Hears-you predicts success; position in the list does not

Ranked and Auto-call attempts with a known position:

| Hears you when called | Attempts | Log requested | Success |
|---|---:|---:|---:|
| Direct (the station itself reported me in the last 15 min) | 560 | 191 | **34 %** |
| Regional (a receiver in its entity, state or grid field did) | 1,212 | 276 | 23 % |
| None (no reports in 15 min) | 1,122 | 154 | 14 % |

The gap holds in every slice:

| Slice | Direct | Regional | None |
|---|---:|---:|---:|
| Ranked clicks | 31 % (440) | 19 % (875) | 12 % (889) |
| Auto-call | 46 % (120) | 32 % (337) | 18 % (233) |
| Ranked, first row | 34 % (184) | 21 % (398) | 13 % (405) |
| Ranked, rows 2-5 | 28 % (179) | 18 % (359) | 11 % (367) |
| Ranked, row 6+ | 29 % (77) | 19 % (118) | 15 % (117) |

Position on its own: first row 20 % (987), rows 2-5 17 % (905), row 6+ 20 % (312). The first row is no more likely to
finish than row 6.

The reason shows in the mix of hears-you states by position. It is about the same at every position: direct is
19 % of first-row calls, 20 % of rows 2-5 and 25 % of row 6+. Next in line does not move stations that hear me up the
list in any way the outcomes can detect.

## Why, in the code

`Ranker.CompareLine` orders stations by: heard in the latest slot, then the bucket (new country, new park, the rest),
contest multiplier, need tier, calling me, heard in its own last slot, and only then chance (`PreferHearsMe`), LoTW use
and the report's SNR. Need tier comes first by design (owner decisions 2026-11-24 and earlier), so hears-you only breaks
ties between stations of the same tier heard in the same slot. Within those ties, `HearsMe.ChanceOf` rates a regional
report the same as a direct one when the SNRs are good (`Good`), and `ReportKey` compares only SNR. So a direct report
does not beat a regional one.

## What the data supports (proposals; none built)

Each of these changes which station Costas suggests or Auto-call calls, so each needs the owner's sign-off (epic
criterion 3).

1. **Direct before regional within the same chance.** Where `ReportKey` now compares only SNR, compare the report's
   kind first, so a station that itself hears me comes before one that is only heard near. This is the smallest
   change. It keeps need tier and slot order, and the data says direct finishes about 1.5 times as often as regional.
2. **Auto-call prefers a station that hears me among equally needed ones.** Auto-call's first pick is the first row, so
   it takes on the same flat mix. Auto-call with a direct report finishes 46 % of the time, and 18 % with none.
   Tying Auto-call's pick to item 1 would raise its rate without changing which needs it chases.
3. **Say why in the row.** The Hears column already shows "Yes, −12" or "heard in Ohio". No new text is proposed:
   the data supports ordering, not more noise.

Not supported: moving hears-you ahead of need tier. A new country with no reports still finishes 12-14 % of the time,
and operators chase needs on purpose.

## Caveats

- Observational. A station that hears me is also one where the band is open between us right now, so part of the gap
  is propagation, not the ranking. That is still what a ranking should use.
- "None" mostly means that nobody near the station uploads to PSK Reporter (see `HearsMe.ChanceOf`), not that it cannot
  hear me.
- Four days, pooled across installs. Re-run after a few weeks, and after any ranking change, with the same query
  (`metric.name:recommendation_outcome`, grouped by source, hears, rank and log_requested).
