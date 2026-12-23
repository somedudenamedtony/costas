# Usage telemetry schema 2

### Usage schema 2: activation and actual operating outcomes

- The startup event carries numeric `telemetry_schema=2`. `contact_logged.mode` now uses the operating submode where
  appropriate (e.g. FT4 instead of MFSK). This is a semantic change; historical MFSK rows cannot be retrospectively
  split. Reported counts remain approximate because offline/opt-out/exit loss and the existing tally cap still apply.
- `activation_milestone` records the first **observed with statistics enabled** occurrence of first_run (new history),
  setup_completed, rig_ready, receive_ready (first successful full FT8/FT4 slot, including an empty one), first_decode
  (first nonempty full slot), first_tx (slotted or keyboard stream), first_qso (local log stored), active_week_2 (age
  days 7–13) and active_month_2 (30–36). Local history remembers a bounded list of milestone names. Properties:
  milestone, install_age (existing age bucket), since_launch (duration bucket for the current app run, not total time
  since install). Existing histories start observing newly instrumented milestones at upgrade; no backfill or
  persistent identifiers. Age milestones are positive activity signals, not exact cohort retention.
- `setup_step_outcome` counts advanced/back/skipped/completed/abandoned/blocked, step name, first_time, coarse
  duration and fixed validation category (invalid_callsign/grid/address/config, radio_not_found, secret_store, etc.).
  Never report the validation text. Only the first close of a wizard instance records abandonment.
- `station_readiness` (once per distinct combination per run) reports only observed radio service readiness,
  opened input/output and whether jt9 was found. This is component availability, not proof of TX safety or audio signal.
  Because it records every combination a run passes through, start-up moments included, it over-counts "not ready".
  `station_readiness_settled` (added December 2026) is sent once a run, 90 s after statistics start, with the same
  radio/input/output/jt9 values, the rig kind (`hamlib`, `vox`, `none`, …) and `received` (yes once a full FT8/FT4 slot
  finished, empty or not). Use it, not `station_readiness`, to count stations that stay without a working part.
  `receive_startup` reports the first finished full FT8/FT4 slot per mode (failed/empty/decoded); first_signal_decoded
  records first nonempty full slot per mode. Both carry a current-run elapsed bucket. Existing hourly decode health
  remains; no additional per-slot events. Radio connection results now also include link category and duration bucket
  for explicit opens; automatic reconnect still reports recovered when it succeeds.
- `qso_attempt_started` and `qso_attempt_outcome` are counted at the **FT8/FT4 contact sequencer**, not button
  clicks. Band, operating mode and source are reported at attempt start; terminal outcome adds whether transmission
  actually began, and elapsed attempt duration (<1m, 1–3m, 3m+). Sources: manual, ranked, repeat, raw, remote,
  autocall, callwhenfree, cq, answer, answerafter, resumed. Manual calls are classified by membership in the current
  station-list snapshot; this is not necessarily the originating UI view (Raw Decodes and remote are explicit).
  Terminal outcomes: log_requested (engine asked the log to save), complete_unlogged (automatic logging off),
  no_reply, answered_other, watchdog, abandoned, guard_refused, tx_fault, and (from December 2026) replaced: a new call,
  answer or resumed contact replaced the attempt; earlier builds report that as abandoned. Actual successful database writes are
  still measured by contact_logged. A resumed contact is a new attempt segment; a replaced attempt ends even though
  the engine does not run its normal Abandon command. Late signoffs and manual logging after a terminal outcome can
  still create a log entry; no second terminal event is created. In-progress attempts lost to crash/exit may have no
  outcome. Do not divide unrelated click counts or database writes by attempts and label that a conversion rate.
- `recommendation_outcome` counts ranked/auto-call/call-when-free attempt completions with source, mode, a coarse
  position in the most recently published Next in line snapshot (first, 2–5, 6+, unknown), hears category, needed/worked
  category and log_requested yes/no. Unknown when the station was not in that snapshot. Observational comparison does
  not prove ranking causality. No calls, exact rank, SNR, grid, frequency or reception reports are included.
- `operating_summary` reports nonoverlapping windows (roughly every six hours, midnight rollover or clean close),
  distinct UTC minutes with observed operator activity (not continuous active time), bucketed successful FT8/FT4
  slot time (not necessarily time a person listened), capped transmission starts (slotted/keyboard, not Tune) and
  local logged contacts. No per-slot or per-minute reports. The existing long-run app_running event now carries
  install_age and active_days_30. Opting out resets unsent summary counters.
- `log_workflow` counts explicit ADIF import/export outcomes, coarse record-count buckets (including duplicates
  merged and skipped on import), and elapsed bucket; never file name/path, contact, or exception. The
  `integration_operation` event counts actual QRZ lookup/sync, eQSL and Wavelog sync, and LoTW sync/upload results
  when a request completes, or its handled failure. Does not count idle polling or imply coverage of all integration
  transactions. More service-specific uploads, Reach subviews, and detailed remote reliability are follow-ups.
- `keyboard_contact_outcome` counts each PSK/RTTY contact once, when it stops being under way. It carries band, mode,
  flow (answer_cq, called_cq, tail_ender: they called right after my last contact with no CQ of mine out), outcome
  (logged, abandoned, watchdog, replaced: a new contact or a CQ took its place) and sent (at least one of my overs
  finished going out). Nothing per character, line or over; no call, text, name, QTH or audio offset. A contact
  logged with Log now after the watchdog stopped it stays counted as watchdog; contact_logged still counts the save.
- `band_changed` (counted, existing) carries `via`: menu, mode, radio (the radio's own dial), remote, cluster, hunt,
  wspr (leaving WSPR) or wspr_hop. Roadmap #280 needs this to tell whether a band insight led to a change; it names no
  station or frequency.

All new events use the existing privacy switch and reporter; local milestone dates/names do not become a tracking ID.
Frequently repeated results use the same six-hour aggregate counters, with the existing bounded tally/overflow policy.
The Sentry mirror receives the same sanitized categories. No new traces or telemetry SDKs are enabled.

### Additions after schema 2 (December 2026)

- `radio_connect` with `result=failed` also carries `reason`, one fixed category from `RadioProblemAdvice.UsageName`:
  port_missing, port_busy, port_permission, no_answer, powered_off, bad_setting, unknown_model, hamlib_wont_start,
  network_not_answering or unknown. It is worked out from the error text and the computer's port list; never the
  text or the port itself. Older builds send `failed` with no reason.
- `setup_tone` with `result=refused` carries `reason`: the same kinds as `tx_refused` (radio_fault, no_audio,
  output_dead, output_muted, band_edge, disabled) or key_failed when keying was tried and failed.

