// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.


using Ft8Client.App.ViewModels;
using Ft8Client.Data.Database;
using Ft8Client.Data.Log;
using Microsoft.Data.Sqlite;

namespace Ft8Client.App.Tests;

public sealed class BackupRestoreViewModelTests : IDisposable
{
    private static readonly DateTime Now = new(2026, 12, 22, 9, 30, 0, DateTimeKind.Utc);
    private readonly string _dir = Directory.CreateTempSubdirectory("ft8restorevm").FullName;
    private int _closed;

    public void Dispose()
    {
        foreach (var file in Directory.EnumerateFiles(_dir, "*.db", SearchOption.AllDirectories)) SqliteDatabase.ReleasePool(file);
        try { Directory.Delete(_dir, recursive: true); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    private string LogPath => Path.Combine(_dir, "costas.db");

    private (string Path, DateOnly Day) Copy(string day, int contacts)
    {
        var folder = Directory.CreateDirectory(Path.Combine(_dir, "backups")).FullName;
        var path = Path.Combine(folder, $"costas-{day}.db");
        var db = new SqliteDatabase(path);
        new QsoRepository(db).UpsertMany(Enumerable.Range(0, contacts).Select(i => new QsoRecord
        {
            ProfileId = "home", Call = "K" + i, Band = "20m", Mode = "FT8", StationCallsign = "W7LIT",
            QsoDateOn = new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc).AddMinutes(i * 3),
        }));
        db.Checkpoint();
        return (path, DateOnly.ParseExact(day, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture));
    }

    private BackupRestoreViewModel Vm(IReadOnlyList<(string Path, DateOnly Day)> copies, bool simulating = false, LogRestoreOutcome? outcome = null) =>
        new(() => copies, new LogRestore(LogPath), () => Now, () => _closed++, simulating, outcome);

    [Fact]
    public void Ctor_Simulating_NotOfferedAndNoCopiesRead()
    {
        var vm = new BackupRestoreViewModel(() => throw new InvalidOperationException("must not be read"), new LogRestore(LogPath), () => Now, () => { }, true, null);

        vm.Available.Should().BeFalse();
        vm.Copies.Should().BeEmpty();
        vm.RestoreCommand.CanExecute(null).Should().BeFalse();
    }

    [Fact]
    public void Ctor_SeveralCopies_NewestSelected()
    {
        var vm = Vm([Copy("2026-12-21", 2), Copy("2026-12-20", 1)]);

        vm.Selected!.Day.Should().Be(new DateOnly(2026, 12, 21));
        vm.Pending.Should().BeFalse();
        vm.Message.Should().BeEmpty();
    }

    [Fact]
    public void Ctor_NoCopies_RestoreDisabled()
    {
        Vm([]).RestoreCommand.CanExecute(null).Should().BeFalse();
    }

    [Fact]
    public void Restore_FirstPress_AsksAndStagesNothing()
    {
        var vm = Vm([Copy("2026-12-21", 3)]);

        vm.RestoreCommand.Execute(null);

        vm.Confirming.Should().BeTrue();
        vm.Message.Should().StartWith("Press Restore again");
        new LogRestore(LogPath).IsPending.Should().BeFalse();
    }

    [Fact]
    public void Restore_SecondPress_StagesTheCopyAndOffersClose()
    {
        var vm = Vm([Copy("2026-12-21", 3)]);

        vm.RestoreCommand.Execute(null);
        vm.RestoreCommand.Execute(null);

        vm.Pending.Should().BeTrue();
        vm.Problem.Should().BeFalse();
        vm.Message.Should().Contain("(3 contacts)");
        new LogRestore(LogPath).IsPending.Should().BeTrue();
        vm.RestoreCommand.CanExecute(null).Should().BeFalse("one copy at a time; cancel first to pick another");
        vm.CloseNowCommand.CanExecute(null).Should().BeTrue();
        _closed.Should().Be(0, "Costas closes only when the operator presses Close");
    }

    [Fact]
    public void Restore_DamagedCopy_SaysSoAndStagesNothing()
    {
        var copy = Copy("2026-12-21", 3);
        File.WriteAllText(copy.Path, "not a database");
        var vm = Vm([copy]);

        vm.RestoreCommand.Execute(null);
        vm.RestoreCommand.Execute(null);

        vm.Pending.Should().BeFalse();
        vm.Problem.Should().BeTrue();
        vm.Message.Should().Be(LogRestoreText.Problem(LogRestoreProblem.Damaged));
        new LogRestore(LogPath).IsPending.Should().BeFalse();
    }

    [Fact]
    public void Restore_CopyDeletedBetweenPresses_SaysItIsGone()
    {
        var copy = Copy("2026-12-21", 3);
        var vm = Vm([copy]);
        vm.RestoreCommand.Execute(null);
        SqliteDatabase.ReleasePool(copy.Path);
        File.Delete(copy.Path);

        vm.RestoreCommand.Execute(null);

        vm.Problem.Should().BeTrue();
        vm.Message.Should().Be(LogRestoreText.Problem(LogRestoreProblem.Missing));
    }

    [Fact]
    public void Restore_OtherCopyPickedAfterFirstPress_AsksAgain()
    {
        var vm = Vm([Copy("2026-12-21", 3), Copy("2026-12-20", 2)]);
        vm.RestoreCommand.Execute(null);

        vm.Selected = vm.Copies[1];
        vm.RestoreCommand.Execute(null);

        vm.Confirming.Should().BeTrue();
        vm.Pending.Should().BeFalse();
    }

    [Fact]
    public void Cancel_AfterStaging_NothingWaitsAndRestoreIsOfferedAgain()
    {
        var vm = Vm([Copy("2026-12-21", 3)]);
        vm.RestoreCommand.Execute(null);
        vm.RestoreCommand.Execute(null);

        vm.CancelCommand.Execute(null);

        vm.Pending.Should().BeFalse();
        new LogRestore(LogPath).IsPending.Should().BeFalse();
        vm.RestoreCommand.CanExecute(null).Should().BeTrue();
        vm.Message.Should().StartWith("Restore cancelled");
    }

    [Fact]
    public void CloseNow_CopyStaged_ClosesCostas()
    {
        var vm = Vm([Copy("2026-12-21", 3)]);
        vm.RestoreCommand.Execute(null);
        vm.RestoreCommand.Execute(null);

        vm.CloseNowCommand.Execute(null);

        _closed.Should().Be(1);
    }

    [Fact]
    public void Ctor_CopyStagedInAnEarlierRun_ShownAsWaiting()
    {
        new LogRestore(LogPath).Stage(Copy("2026-12-21", 3).Path, Now);

        var vm = Vm([]);

        vm.Pending.Should().BeTrue();
        vm.Message.Should().Be(LogRestoreText.StillWaiting);
        vm.CancelCommand.CanExecute(null).Should().BeTrue();
    }

    [Fact]
    public void Ctor_RestoreFailedAtStart_ShownAsAProblem()
    {
        var outcome = new LogRestoreOutcome(false, LogRestoreProblem.CouldNotSwap, 0, null, "The file is in use.");

        var vm = Vm([], outcome: outcome);

        vm.Problem.Should().BeTrue();
        vm.Message.Should().Contain("The file is in use").And.Contain("tries again");
    }

    [Fact]
    public void Refresh_SameCopies_KeepsTheQuestion()
    {
        var copies = new List<(string, DateOnly)> { Copy("2026-12-21", 3) };
        var vm = Vm(copies);
        vm.RestoreCommand.Execute(null);

        vm.Refresh();

        vm.Confirming.Should().BeTrue();
    }

    [Fact]
    public void Refresh_FolderUnreadable_NoCopies()
    {
        var vm = new BackupRestoreViewModel(() => throw new UnauthorizedAccessException(), new LogRestore(LogPath), () => Now, () => { }, false, null);

        vm.Copies.Should().BeEmpty();
        vm.Selected.Should().BeNull();
    }

    [Fact]
    public void Outcome_RestoredWithOldLogKept_NamesTheKeptFile()
    {
        var text = LogRestoreText.Outcome(new LogRestoreOutcome(true, LogRestoreProblem.None, 12, Path.Combine(_dir, "costas-before-restore-20261222-093000.db")));

        text.Should().Be("Restored the log from a backup copy: 12 contacts. Your log from before is kept as costas-before-restore-20261222-093000.db.");
    }

    [Fact]
    public void Outcome_CopyDamaged_LogAsItWasAndWhy()
    {
        LogRestoreText.Outcome(new LogRestoreOutcome(false, LogRestoreProblem.Damaged, 0, null))
            .Should().Be("The backup copy waiting to be restored could not be used, so your log is as it was. That copy is damaged and cannot be restored.");
    }
}
