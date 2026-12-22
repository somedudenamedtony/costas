// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.

using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Ft8Client.Data.Database;

namespace Ft8Client.App.ViewModels;

/// <summary>
/// Restore on Settings › Logbooks › Backups: pick a daily copy, press Restore twice, and it is staged to become the log
/// the next time Costas starts (<see cref="LogRestore"/>). Nothing is swapped while Costas runs, and a staged copy can be
/// cancelled until then. Not offered in simulation.
/// </summary>
public sealed partial class BackupRestoreViewModel : ObservableObject
{
    private readonly Func<IReadOnlyList<(string Path, DateOnly Day)>> _copies;
    private readonly LogRestore _restore;
    private readonly Func<DateTime> _utcNow;
    private readonly Action _close;

    /// <summary>Creates it. <paramref name="startOutcome"/> is what happened at start to a restore that was waiting.</summary>
    public BackupRestoreViewModel(Func<IReadOnlyList<(string Path, DateOnly Day)>> copies, LogRestore restore, Func<DateTime> utcNow, Action close,
        bool simulating, LogRestoreOutcome? startOutcome)
    {
        _copies = copies;
        _restore = restore;
        _utcNow = utcNow;
        _close = close;
        Available = !simulating;
        Pending = Available && SafePending();
        Message = startOutcome is not null ? LogRestoreText.Outcome(startOutcome) : Pending ? LogRestoreText.StillWaiting : string.Empty;
        Problem = startOutcome is { Restored: false };
        Refresh();
    }

    /// <summary>The daily copies, newest first.</summary>
    public ObservableCollection<BackupCopyChoice> Copies { get; } = [];

    /// <summary>False in simulation, where the log is not the operator's.</summary>
    public bool Available { get; }

    /// <summary>The copy Restore would use.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(RestoreCommand))]
    public partial BackupCopyChoice? Selected { get; set; }

    /// <summary>True after Restore was pressed once; the second press stages the copy.</summary>
    [ObservableProperty]
    public partial bool Confirming { get; set; }

    /// <summary>True when a copy waits for the next start.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(RestoreCommand), nameof(CancelCommand), nameof(CloseNowCommand))]
    public partial bool Pending { get; set; }

    /// <summary>What the last action did, or why it could not.</summary>
    [ObservableProperty]
    public partial string Message { get; set; } = string.Empty;

    /// <summary>True when <see cref="Message"/> reports a failure.</summary>
    [ObservableProperty]
    public partial bool Problem { get; set; }

    partial void OnSelectedChanged(BackupCopyChoice? value) => Confirming = false;

    /// <summary>Reads the copies again, keeping the selected day when it is still there.</summary>
    public void Refresh()
    {
        if (!Available) return;
        var keep = Selected?.Day;
        IReadOnlyList<(string Path, DateOnly Day)> found;
        try
        {
            found = _copies();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            found = [];
        }
        // Unchanged (the usual case when this runs after a contact is logged): leave the list and a half-done confirm alone.
        if (found.Select(f => f.Path).SequenceEqual(Copies.Select(c => c.Path), StringComparer.Ordinal)) return;
        Copies.Clear();
        foreach (var (path, day) in found) Copies.Add(new BackupCopyChoice(path, day));
        Selected = Copies.FirstOrDefault(c => c.Day == keep) ?? Copies.FirstOrDefault();
    }

    private bool CanRestore() => Available && !Pending && Selected is not null;

    /// <summary>First press asks; the second checks the copy and stages it.</summary>
    [RelayCommand(CanExecute = nameof(CanRestore))]
    private void Restore()
    {
        if (Selected is not { } copy) return;
        if (!Confirming)
        {
            Confirming = true;
            Problem = false;
            Message = LogRestoreText.Confirm(copy.Day);
            return;
        }
        Confirming = false;
        try
        {
            var check = _restore.Stage(copy.Path, _utcNow());
            Problem = !check.Ok;
            Message = check.Ok ? LogRestoreText.Ready(copy.Day, check.Contacts) : LogRestoreText.Problem(check.Problem);
            Pending = check.Ok;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Problem = true;
            Message = Localization.Loc.F("Could not prepare the copy: {0}.", ex.Message.TrimEnd('.'));
        }
    }

    /// <summary>Drops the staged copy, so the next start opens the log as it is.</summary>
    [RelayCommand(CanExecute = nameof(Pending))]
    private void Cancel()
    {
        try
        {
            _restore.Cancel();
            Pending = false;
            Problem = false;
            Message = Localization.Loc.T("Restore cancelled. Your log stays as it is.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Problem = true;
            Message = Localization.Loc.F("Could not cancel: {0}.", ex.Message.TrimEnd('.'));
        }
    }

    /// <summary>Closes Costas the normal way, so the copy is swapped in when it is opened again.</summary>
    [RelayCommand(CanExecute = nameof(Pending))]
    private void CloseNow() => _close();

    private bool SafePending()
    {
        try
        {
            return _restore.IsPending;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}
