# Costas product roadmap

The [GitHub project](https://github.com/users/somedudenamedtony/projects/1) is the live backlog and status source; the [public roadmap](../manual/roadmap.md) communicates product direction. This document records the initial planning decisions and outcome measures, not a second status tracker.

## Planning principles

- Now / Next / Later are relative investment horizons, not promised dates.
- P0 = most urgent core station reliability; P1 = important product outcomes; P2 = selective expansion. Revisit priorities as evidence accumulates.
- Start with the improved telemetry (PR #273) and operator feedback. Measure real outcomes, rather than feature clicks alone. Anonymous daily IDs are not lifetime distinct operators.
- Preserve explicit operator decisions and safety boundaries. No changes to on-air behavior or automation without owner approval. Never expose private logs, credentials or identifying telemetry.
- Existing detailed technical specifications remain authoritative; this roadmap does not replace them.

## Initiatives and initial work breakdown

### [#275 Station Reliability & Onboarding](https://github.com/somedudenamedtony/costas/issues/275) — P0, Now

Make it straightforward to get a real station receiving and ready for a first contact, with actionable recovery when hardware or setup fails.

**Outcome measures:** First-run milestones, setup completion, radio connection outcomes and first decode/QSO; compare across versions and supported platforms without treating anonymous daily IDs as unique operators.

- [#281 First-run activation and guided recovery](https://github.com/somedudenamedtony/costas/issues/281) — P0, Now
  - [#294 Audit first-run station readiness and setup exits](https://github.com/somedudenamedtony/costas/issues/294) — first pass: [audits/2026-12-first-run-readiness.md](audits/2026-12-first-run-readiness.md)
- [#285 Radio and audio compatibility & recovery](https://github.com/somedudenamedtony/costas/issues/285) — P0, Now
  - [#297 Build a rig compatibility and connection-fault triage matrix](https://github.com/somedudenamedtony/costas/issues/297) — first pass: [audits/2026-12-rig-compatibility.md](audits/2026-12-rig-compatibility.md)

### [#276 Assisted Operating](https://github.com/somedudenamedtony/costas/issues/276) — P1, Now

Improve the workflows that operators already use: calling, answering, Auto-call and Call When Free, without reducing deliberate operator control.

**Outcome measures:** Attempt outcomes by source and mode, recovery reasons, time to complete, and explicit cancellation/stop outcomes; review safety regressions.

- [#282 Contact and automation outcome quality](https://github.com/somedudenamedtony/costas/issues/282) — P1, Now
  - [#296 Define successful-contact and automation KPI baseline](https://github.com/somedudenamedtony/costas/issues/296) — first pass: [audits/2026-12-contact-outcome-baseline.md](audits/2026-12-contact-outcome-baseline.md)
- [#284 Operator control and clear automation feedback](https://github.com/somedudenamedtony/costas/issues/284) — P1, Next
  - Findings: [automation states, December 2026](audits/2026-12-automation-states.md)

### [#279 Station Intelligence](https://github.com/somedudenamedtony/costas/issues/279) — P1, Next

Help technically minded operators decide whom to call and when, with understated recommendations backed by data.

**Outcome measures:** Recommendation outcomes and feature use, quality of signal/propagation evidence, and operator feedback; no causal claims from unadjusted observational comparisons.

- [#283 Evidence-based station ranking](https://github.com/somedudenamedtony/costas/issues/283) — P1, Next
  - Findings: [ranking evidence, December 2026](audits/2026-12-ranking-evidence.md)
- [#280 Reach and propagation intelligence](https://github.com/somedudenamedtony/costas/issues/280) — P1, Next
  - Findings: [Reach, awards and spots review, December 2026](audits/2026-12-reach-review.md)

### [#277 Integrations & Logging](https://github.com/somedudenamedtony/costas/issues/277) — P1, Now

Make Costas a trustworthy home for station logs, external services and established amateur-radio workflows.

**Outcome measures:** Actual operation success/outcome for configured services, accurate import/merge/export, recoverable logs, and user feedback.

- [#286 Logbook transaction reliability](https://github.com/somedudenamedtony/costas/issues/286) — P1, Now
  - [#298 Audit integration operation outcomes and unresolved status](https://github.com/somedudenamedtony/costas/issues/298)
- [#287 Log migration, backup and interoperability](https://github.com/somedudenamedtony/costas/issues/287) — P1, Next
  - Findings: [log portability check, December 2026](audits/2026-12-log-portability.md)

### [#278 Expanded Capabilities](https://github.com/somedudenamedtony/costas/issues/278) — P2, Later

Expand supported workflows and modes selectively where community demand and evidence justify investment, while protecting FT8/FT4 quality.

**Outcome measures:** Feature demand, actual engagement, interoperability and on-air validation for any new mode.

- [#290 Mode and contest validation](https://github.com/somedudenamedtony/costas/issues/290) — P2, Next
  - December 2026 fixture inventory, on-air checklist and demand: [audit](audits/2026-12-mode-validation.md)
- [#288 Community-requested modes and capabilities discovery](https://github.com/somedudenamedtony/costas/issues/288) — P2, Later
  - December 2026 requests and proposed go/no-go: [audit](audits/2026-12-mode-requests.md)
- [#302 macOS build (Apple Silicon)](https://github.com/somedudenamedtony/costas/issues/302) — P2, Later

### [#274 Costas Blackbox](https://github.com/somedudenamedtony/costas/issues/274) — P1, Next

Let an operator connect a Raspberry Pi to a radio, join Wi-Fi, and use Costas from an iPad or other browser without a laptop attached to the station. A headless, locally operated appliance is the initial target, not a new cloud service.

**Outcome measures:** A repeatable Pi install, safe headless operation, local provisioning and iPad install/use, recovery and logs preserved; validate with real hardware before claiming availability.

- [#289 ARM64 feasibility and headless station architecture](https://github.com/somedudenamedtony/costas/issues/289) — P1, Now
  - [#295 Spike Raspberry Pi ARM64 dependency and decode feasibility](https://github.com/somedudenamedtony/costas/issues/295)
  - [#299 Design desktop/headless shared station host](https://github.com/somedudenamedtony/costas/issues/299)
- [#291 Local network onboarding and discovery](https://github.com/somedudenamedtony/costas/issues/291) — P1, Next
- [#293 Tablet-first PWA and station configuration](https://github.com/somedudenamedtony/costas/issues/293) — P1, Next
- [#292 Appliance deployment, updates and pilot validation](https://github.com/somedudenamedtony/costas/issues/292) — P2, Later

## First execution cycle

Start by collecting sufficient release coverage for activation, contact and integration outcome analysis, and run the Blackbox ARM64 feasibility spike in parallel as capacity allows. Validate the assumptions before committing to implementation. Review the roadmap regularly with operator feedback and observed failures.

The Blackbox concept is a local headless appliance, not a hosted service; it is gated on real Pi radio/audio/decoder feasibility. No release date or hardware support promise is implied.
