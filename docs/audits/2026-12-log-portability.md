# Log portability check (roadmap #287), December 2026

Checked on main at 2026-12-22: the WSJT-X move-in, ADIF import and export, and the daily backup with its restore steps.
Measurements were taken on a 4-core cloud Linux machine with a file database, as Costas uses.

## Import and export at scale

Synthetic WSJT-X style logs, with every 50th record written twice in a row as a repeat:

| Records | Import | Same file again | Export | Export into an empty log | Backup |
|--------:|-------:|----------------:|-------:|-------------------------:|-------:|
| 2,000   | 0.9 s  | 0.7 s           | 0.2 s  | 0.5 s                    | <0.1 s |
| 20,000  | 5.6 s  | 4.6 s           | 0.8 s  | 4.0 s                    | <0.1 s |
| 100,000 | 25.8 s | 27.8 s          | 4.1 s  | 24.2 s                   | 0.1 s  |

Time grows linearly, at about 0.26 ms per record, because the duplicate lookup uses the
`ix_qso_call_band_nocase` index. Repeated records were merged every time: 100,000 records gave 97,952 contacts. A
second import added nothing, and an export imported into an empty log gave back the same contacts.

The move-in shows a progress bar for decodes (ALL.TXT) but not for the log itself. A 100,000-contact log takes
about half a minute with only a busy indicator. That is acceptable, but a progress line would help for large logs.

## Backups and restore

The daily copy is SQLite's online backup, so it keeps everything in the database: LoTW, eQSL and QRZ confirmation
state, upload state, the operator's edits, and the list of deleted contacts (a deleted contact stays deleted after a
restore). The settings copy keeps every station profile.

**Found and fixed:** following the manual's restore steps could silently fail to restore. Costas keeps its log in
SQLite's WAL mode, and its pooled connections stayed open until the process ended, so a `costas.db-wal` file holding
recent changes was left beside `costas.db` after every exit. When an operator renamed `costas.db` and copied a
backup in, SQLite replayed that leftover WAL onto the backup on the next start. The "restored" log was then the
current log again, and the copy kept aside was missing everything that was still in the WAL. A test reproduces
this: a 200-contact backup came back with 2,150 contacts. The fix:

- `SqliteDatabase.Checkpoint()` writes the WAL into `costas.db` and closes the pooled connections. Costas calls it
  on exit, after everything that writes to the log has stopped, so a clean exit leaves `costas.db` complete on its
  own and no WAL beside it.
- The manual's restore steps now say to move `costas.db-wal` and `costas.db-shm` out together with the old log.
  Those files can still be there after a crash or a power cut.

**Follow-up, built:** a Restore button on Settings › Logbooks › Backups (`LogRestore`). It checks the chosen copy
(integrity check, a Costas log, not from a newer version) and stages it beside the log. On the next start, before the
log is opened, it sets the current log aside whole with its journal and moves the copy in. Every step is a rename on
the same disk. A failed move puts back what had moved, a start after a crash part-way finishes the job, and a copy
damaged after staging is dropped with the log left as it was.

## Not covered yet

- UDP and logger handoff gaps (criterion 3) were not examined in this pass.
- Real WSJT-X logs from other operators (unusual fields, very old versions) beyond the samples in `samples/adif/`.
