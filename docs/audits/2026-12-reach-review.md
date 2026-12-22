# Reach, awards and spots: what operators use and where the evidence is weak (roadmap #280), December 2026

First pass, 2026-12-22, for criterion 1 of epic #280. Usage numbers come from the Sentry mirror of the usage events,
last 14 days; code facts come from main. Report only.

## What gets opened, and what gets acted on

| Surface | Opens (14 days) | Installs that ever opened it | Action it offers | Actions taken |
|---|---:|---:|---|---:|
| Operate | 1,392 | 61 | everything | - |
| Log | 1,017 | 50 | - | - |
| Raw decodes | 367 | 51 | Call | - |
| **Reach** | 274 | 45 | none (one "mark" toggle) | - |
| **Awards** | 115 | 42 | Go to a cluster spot | `cluster_go` 0 |
| Hunt list | - | 1 added | Go | `hunt_go` 5 |

"Installs that ever opened it" is `feature_first_use` for the view. 61 installs opened Operate in the window, so
about three in four of them opened Reach and two in three opened Awards. People look. They almost never act from
these screens, and Reach gives them nothing to act with.

## Findings

1. **Reach is read-only, so its value cannot be measured.** The Activity tab says which bands are open from your area,
   but nothing on it changes band, and `band_changed` does not record where a change came from (menu, the radio's
   own dial, the quiet-band "go to" link, the phone, a cluster or Hunt "Go"). So there is no way to tell whether a
   Reach insight ever led to a band change or a contact.
2. **The awards-to-spot path is unused.** Awards' Go to cluster spot had no uses in 14 days, and the Hunt list had
   one entry added. Either the needs shown there are not what people chase, or the spot path is not discoverable.
   Telemetry cannot yet tell which.
3. **Weak evidence cases** (data that looks like an observation but is not one):
   - *Hears you "none"* mostly means nobody near the station uploads to PSK Reporter, not that it cannot hear you
     (`HearsMe.ChanceOf`). The [ranking evidence](2026-12-ranking-evidence.md) shows these still finish 12-14 % of
     the time.
   - *Band menu activity on bands not being watched* is an estimate from 30-second samples. PR #319 ("Not checked
     yet", "Last checked N min ago") separates observed from missing or stale for the band menu. That is criterion 2's
     pattern, and it is still open.
   - *Map dots for stations without a grid* fall back to the country's position in `cty.dat`
     (`HeardMapViewModel`). For large countries the dot can be far from the station, and nothing marks it as
     approximate. Distances and bearings no longer do this (PR #312).

## Proposals (none built; ordered by cost)

1. **Record where a band change came from** (telemetry only): add `via` to `band_changed` (`menu`, `radio`, `quiet`,
   `remote`, `cluster`, `hunt`, `wspr`). This is the measurement criterion 3 needs before anything new is built.
2. **Mark approximate positions** on the heard and contact maps (a hollow dot or "near" in the tooltip) for stations
   placed by country. This is display only.
3. **Let Reach's Activity tab act**: a band row could switch band, through the same path as the band menu (with its
   guards). This changes the screen, so it needs the owner's call, and finding 1 should be measured first.
4. Merge PR #319, which covers criterion 2's observed vs. missing distinction for the band menu.

Criterion 3 (validate against live sessions and feedback) is not something this review can do.
