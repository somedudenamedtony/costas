-- QRZ's own confirmation (APP_QRZLOG_STATUS C), kept apart from the combined `confirmed` flag because QRZ's awards credit
-- only QRZ Logbook confirmations (docs/02-ui-spec.md, Awards, QRZ.com awards). Existing rows take it from the QRZ record
-- they were stored from; a confirmation QRZ has since withdrawn (confirmed = 0) does not count.
ALTER TABLE qso ADD COLUMN qrz_confirmed INTEGER NOT NULL DEFAULT 0;
UPDATE qso SET qrz_confirmed = 1
WHERE confirmed = 1 AND raw_adif IS NOT NULL AND instr(lower(raw_adif), '<app_qrzlog_status:1>c') > 0;
