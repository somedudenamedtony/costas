-- Hours the operator listened on each band (docs/02-ui-spec.md, Awards, "when to look"): one row per UTC day, UTC hour, band and
-- mode, counting the receive slots decoded there. "When to look" uses it to tell "not heard" from "not listening".
-- Real receive only: simulation and replay write nothing. Rows older than two years are deleted.
CREATE TABLE band_watch (
  day_utc TEXT    NOT NULL,
  hour    INTEGER NOT NULL,
  band    TEXT    NOT NULL,
  mode    TEXT    NOT NULL,
  slots   INTEGER NOT NULL,
  PRIMARY KEY (day_utc, hour, band, mode)
);
