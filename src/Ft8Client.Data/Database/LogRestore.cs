// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.


using System.Globalization;
using Dapper;
using Microsoft.Data.Sqlite;

namespace Ft8Client.Data.Database;

/// <summary>
/// Puts a backup copy back as the log. It works in two steps so that the live log is never swapped while it is open:
/// <see cref="Stage"/> checks the copy and places it beside the log as <c>restore-pending.db</c>, and
/// <see cref="ApplyPending"/>, called when Costas starts and before the log is opened, sets the current log aside whole
/// (with its journal) as <c>costas-before-restore-…db</c> and moves the staged copy in. Every step is a rename on the
/// same disk, and a start after a crash part-way finishes the job, so the log from before is always kept.
/// </summary>
public sealed class LogRestore(string databasePath)
{
    private const string PendingName = "restore-pending.db";
    private static readonly string[] Companions = ["-wal", "-shm"];

    private string Folder => Path.GetDirectoryName(Path.GetFullPath(databasePath))!;

    /// <summary>The staged copy waiting for the next start.</summary>
    public string PendingPath => Path.Combine(Folder, PendingName);

    /// <summary>True when a copy is staged.</summary>
    public bool IsPending => File.Exists(PendingPath);

    /// <summary>
    /// Checks <paramref name="backupPath"/> and, when it can be restored, copies it beside the log for the next start.
    /// The backup file itself is only read. Throws <see cref="IOException"/> or <see cref="UnauthorizedAccessException"/>
    /// when the copy cannot be written.
    /// </summary>
    public LogRestoreCheck Stage(string backupPath, DateTime nowUtc)
    {
        if (!File.Exists(backupPath)) return new LogRestoreCheck(LogRestoreProblem.Missing, 0, null);
        var tmp = PendingPath + ".tmp";
        DeleteWithCompanions(tmp);
        File.Copy(backupPath, tmp);
        // Checked on the copy, so SQLite never writes beside the backup.
        var check = Check(tmp);
        if (!check.Ok)
        {
            DeleteWithCompanions(tmp);
            return check;
        }
        File.SetLastWriteTimeUtc(tmp, nowUtc);
        File.Move(tmp, PendingPath, overwrite: true);
        return check;
    }

    /// <summary>Drops a staged copy, so the next start opens the log as it is.</summary>
    public void Cancel() => DeleteWithCompanions(PendingPath);

    /// <summary>
    /// Run at start, before the log is opened. Does nothing and returns null when no copy is staged. Otherwise checks the
    /// staged copy again, sets the current log and its journal aside under one name, and moves the copy in. A damaged
    /// copy is dropped and the log is left as it is. When files cannot be moved, what was moved is put back, the copy
    /// stays staged and the next start tries again.
    /// </summary>
    public LogRestoreOutcome? ApplyPending()
    {
        if (!IsPending) return null;
        var check = Check(PendingPath);
        if (!check.Ok)
        {
            Cancel();
            return new LogRestoreOutcome(false, check.Problem, 0, null);
        }
        var stamp = File.GetLastWriteTimeUtc(PendingPath).ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
        var aside = Path.Combine(Folder, Path.GetFileNameWithoutExtension(databasePath) + "-before-restore-" + stamp + Path.GetExtension(databasePath));
        var moved = new List<(string From, string To)>();
        try
        {
            if (File.Exists(databasePath))
            {
                FoldJournal(databasePath);
                // Taken already only when an earlier try failed after Costas made a new log: keep both.
                for (var n = 2; File.Exists(aside); n++)
                    aside = Path.Combine(Folder, Path.GetFileNameWithoutExtension(databasePath) + "-before-restore-" + stamp + "-" + n.ToString(CultureInfo.InvariantCulture) + Path.GetExtension(databasePath));
                // The journal first and the log last: a crash in between leaves the log in place for the next try.
                foreach (var c in Companions)
                    if (File.Exists(databasePath + c))
                    {
                        File.Move(databasePath + c, aside + c);
                        moved.Add((databasePath + c, aside + c));
                    }
                File.Move(databasePath, aside);
                moved.Add((databasePath, aside));
            }
            File.Move(PendingPath, databasePath);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            for (var i = moved.Count - 1; i >= 0; i--)
            {
                try
                {
                    File.Move(moved[i].To, moved[i].From);
                }
                catch (Exception back) when (back is IOException or UnauthorizedAccessException)
                {
                    // Left under the kept name; the next start finds the log missing and the copy still staged.
                }
            }
            return new LogRestoreOutcome(false, LogRestoreProblem.CouldNotSwap, 0, null, ex.Message);
        }
        return new LogRestoreOutcome(true, LogRestoreProblem.None, check.Contacts, File.Exists(aside) ? aside : null);
    }

    /// <summary>Whether a database file can be restored, and what it holds. Opens it read-write without pooling.</summary>
    public static LogRestoreCheck Check(string path)
    {
        if (!File.Exists(path)) return new LogRestoreCheck(LogRestoreProblem.Missing, 0, null);
        try
        {
            using var c = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path, Mode = SqliteOpenMode.ReadWrite, Pooling = false }.ToString());
            c.Open();
            if (!string.Equals(c.ExecuteScalar<string>("PRAGMA integrity_check;"), "ok", StringComparison.OrdinalIgnoreCase))
                return new LogRestoreCheck(LogRestoreProblem.Damaged, 0, null);
            if (c.ExecuteScalar<long>("SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name='qso'") == 0)
                return new LogRestoreCheck(LogRestoreProblem.NotALog, 0, null);
            if (SqliteDatabase.Version(c) > SqliteDatabase.LatestVersion)
                return new LogRestoreCheck(LogRestoreProblem.NewerVersion, 0, null);
            var count = c.ExecuteScalar<int>("SELECT COUNT(*) FROM qso");
            var newest = c.ExecuteScalar<string?>("SELECT MAX(qso_date_on) FROM qso");
            return new LogRestoreCheck(LogRestoreProblem.None, count, ParseUtc(newest));
        }
        catch (SqliteException)
        {
            return new LogRestoreCheck(LogRestoreProblem.Damaged, 0, null);
        }
    }

    // Writes the journal into the file so the copy set aside is whole on its own; a log SQLite cannot open is set aside
    // as it is, journal included.
    private static void FoldJournal(string path)
    {
        try
        {
            using var c = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path, Mode = SqliteOpenMode.ReadWrite, Pooling = false }.ToString());
            c.Open();
            c.Execute("PRAGMA wal_checkpoint(TRUNCATE);");
        }
        catch (SqliteException)
        {
        }
    }

    private static DateTime? ParseUtc(string? text) =>
        DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var t) ? t : null;

    private static void DeleteWithCompanions(string path)
    {
        File.Delete(path);
        foreach (var c in Companions) File.Delete(path + c);
    }
}
