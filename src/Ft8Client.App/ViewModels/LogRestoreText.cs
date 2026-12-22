// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.

using System.Globalization;
using Ft8Client.App.Localization;
using Ft8Client.Data.Database;

namespace Ft8Client.App.ViewModels;

/// <summary>The words for restoring a daily copy of the log (Settings › Logbooks › Backups and the status line).</summary>
public static class LogRestoreText
{
    /// <summary>A copy's day as the list shows it, in the operator's language.</summary>
    public static string Day(DateOnly day) => day.ToString("D", CultureInfo.CurrentCulture);

    /// <summary>Why a copy cannot be restored.</summary>
    public static string Problem(LogRestoreProblem problem) => problem switch
    {
        LogRestoreProblem.Missing => Loc.T("That copy is no longer in the backups folder."),
        LogRestoreProblem.Damaged => Loc.T("That copy is damaged and cannot be restored."),
        LogRestoreProblem.NotALog => Loc.T("That file is not a Costas log."),
        LogRestoreProblem.NewerVersion => Loc.T("That copy was made by a newer version of Costas. Update Costas to restore it."),
        LogRestoreProblem.CouldNotSwap => Loc.T("The log files could not be swapped."),
        _ => string.Empty,
    };

    /// <summary>Asked after the first press of Restore.</summary>
    public static string Confirm(DateOnly day) =>
        Loc.F("Press Restore again to go back to the copy from {0}. Contacts logged since then leave the log, but your current log is kept in the data folder.", Day(day));

    /// <summary>Once a copy is staged.</summary>
    public static string Ready(DateOnly day, int contacts) =>
        Loc.F("The copy from {0} ({1} contacts) becomes your log the next time Costas starts. Close Costas and open it again to finish.", Day(day), contacts.ToString("N0", CultureInfo.CurrentCulture));

    /// <summary>A copy staged in an earlier run that has not been swapped in yet.</summary>
    public static string StillWaiting => Loc.T("A copy is waiting to become your log the next time Costas starts.");

    /// <summary>What happened at start to a restore that was waiting.</summary>
    public static string Outcome(LogRestoreOutcome o)
    {
        if (o.Restored)
        {
            var count = o.Contacts.ToString("N0", CultureInfo.CurrentCulture);
            return o.KeptAs is { } kept
                ? Loc.F("Restored the log from a backup copy: {0} contacts. Your log from before is kept as {1}.", count, Path.GetFileName(kept))
                : Loc.F("Restored the log from a backup copy: {0} contacts.", count);
        }
        return o.Problem == LogRestoreProblem.CouldNotSwap
            ? Loc.F("Could not restore the backup copy ({0}). Your log is as it was, and Costas tries again when it next starts; cancel that in Settings, Logbooks, Backups.", (o.Error ?? string.Empty).TrimEnd('.'))
            : Loc.F("The backup copy waiting to be restored could not be used, so your log is as it was. {0}", Problem(o.Problem));
    }
}
