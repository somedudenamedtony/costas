# Costas Roadmap

Costas is evolving into a more reliable, capable digital-mode station companion. This roadmap shows the areas we're focusing on, rather than a schedule of promised releases.

[Follow the live roadmap on GitHub](https://github.com/users/somedudenamedtony/projects/1) · [Share an idea or report a problem](https://github.com/somedudenamedtony/costas/issues)

## Now — improving the core experience

- **[Station reliability and onboarding](https://github.com/somedudenamedtony/costas/issues/275):** Make getting a radio connected, receiving signals and completing a first contact easier. Improve hardware compatibility, diagnostics and recovery.
- **[Assisted operating](https://github.com/somedudenamedtony/costas/issues/276):** Improve contact workflows, automation feedback and operator control.
- **[Integrations and logging](https://github.com/somedudenamedtony/costas/issues/277):** Make logbook operations, existing services and moving from other applications more dependable.

## Next — making the station more useful

- **[Station intelligence](https://github.com/somedudenamedtony/costas/issues/279):** Explore clearer station recommendations and useful band and propagation insights, with the operator remaining in control.
- **[Costas Blackbox](https://github.com/somedudenamedtony/costas/issues/274):** A planned headless Raspberry Pi station appliance. Connect the Pi to your radio and operate Costas from an iPad or other browser on your local network. The goal is no laptop tethered to the radio.

### Costas Blackbox: your radio, your tablet

The first milestone is proving ARM64 decoding, radio control and audio on real Raspberry Pi hardware. A first check that needs no Pi has passed: on a 64-bit ARM Linux machine in GitHub's cloud, Costas builds, its receive and radio tests pass, and it decodes FT8 and FT4 recordings in time. That machine is faster than a Pi, so real Pi hardware is still the test that counts. If that succeeds, the next milestones are Wi-Fi onboarding and device discovery, a tablet-friendly installable web app (PWA), and a repeatable appliance installation with updates and recovery.

Blackbox is a proposed project, not an available product. Supported hardware and release timing are not yet established.

## Later — expanding capabilities thoughtfully

- **[Expanded capabilities](https://github.com/somedudenamedtony/costas/issues/278):** Validate existing modes and contest workflows, then evaluate community-requested capabilities such as CW. A request on the roadmap is not a commitment to implement it.
- **[macOS build](https://github.com/somedudenamedtony/costas/issues/302):** A native build for Apple Silicon Macs, alongside Windows and Linux. It will be offered only after it has been checked with a real radio on a Mac; no release timing is set.

## Get involved

The [GitHub roadmap](https://github.com/users/somedudenamedtony/projects/1) contains the initiatives, smaller work items and their current status. Feedback from operators using real stations is especially valuable. Priorities can change as we learn what works; Now, Next and Later describe relative focus, not delivery dates.

Costas will continue to prioritize deliberate operator control and safe station operation as new capabilities are explored.
