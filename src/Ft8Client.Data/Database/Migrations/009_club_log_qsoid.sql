-- The identifier returned by the Club Log REST API. Existing contacts remain unchanged.
ALTER TABLE qso ADD COLUMN club_log_qso_id INTEGER;
