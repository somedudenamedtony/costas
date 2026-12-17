// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.

using System.Globalization;
using Ft8Client.App.ViewModels;
using Ft8Client.Core.Geo;
using Ft8Client.Data.Adif;
using Ft8Client.Data.Database;
using Ft8Client.Data.Log;
using Ft8Client.Data.Reference;
using Ft8Client.Data.Wsjtx;

namespace Ft8Client.App.Tests;

public sealed class WsjtxMoveInViewModelTests : IDisposable
{
    private static readonly CountryFile Countries = ReferenceData.LoadCountries();
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "costas-movein-" + Guid.NewGuid().ToString("N"));
    private readonly Microsoft.Data.Sqlite.SqliteConnection _keep;
    private readonly QsoRepository _repo;
    private int _logChanged;

    public WsjtxMoveInViewModelTests()
    {
        _repo = new QsoRepository(SqliteDatabase.InMemory(out _keep));
        Directory.CreateDirectory(Data);
        File.Copy(Path.Combine(TestPaths.Samples, "adif", "wsjtx_log.adi"), Path.Combine(Data, WsjtxLocator.LogFileName));
        File.Copy(Path.Combine(TestPaths.Samples, "wsjtx", "ALL.TXT"), Path.Combine(Data, "ALL.TXT"));
    }

    private string Data => Path.Combine(_dir, "WSJT-X");

    private string Journal => Path.Combine(_dir, "journal");

    public void Dispose()
    {
        _keep.Dispose();
        try
        {
            Directory.Delete(_dir, true);
        }
        catch (IOException)
        {
        }
    }

    private WsjtxMoveInViewModel Make(Action? onLogChanged = null, IReadOnlyList<WsjtxInstall>? installs = null) =>
        new(() => installs ?? [new WsjtxInstall("WSJT-X", null, Data)], _repo, Countries, () => ("home", "W7LIT"), Journal, () =>
        {
            _logChanged++;
            onLogChanged?.Invoke();
        });

    [Fact]
    public async Task Start_LogAndDecodes_BothBroughtIn()
    {
        var vm = Make();
        vm.HasSources.Should().BeTrue();
        vm.Sources.Single().Details.Should().Contain("Log").And.Contain("Decodes: 1 files");

        await vm.StartCommand.ExecuteAsync(null);

        vm.Running.Should().BeFalse();
        _repo.List().Should().NotBeEmpty().And.OnlyContain(q => q.Source == QsoSource.Wsjtx);
        _repo.PendingLotw("W7LIT").Should().BeEmpty();
        _logChanged.Should().Be(1);
        File.Exists(Path.Combine(Journal, "decodes-2018-12-wsjtx.txt")).Should().BeTrue();
        vm.Status.Should().Contain("Log from WSJT-X:").And.Contain("Decodes from WSJT-X: 14 lines added.");
    }

    [Fact]
    public async Task Start_DecodesOnly_LogLeftAlone()
    {
        var vm = Make();
        vm.IncludeLog = false;

        await vm.StartCommand.ExecuteAsync(null);

        _repo.Count().Should().Be(0);
        vm.Status.Should().NotContain("Log from");
        vm.Status.Should().Contain("14 lines added");
    }

    [Fact]
    public async Task Start_LogOnly_NoJournal()
    {
        var vm = Make();
        vm.IncludeDecodes = false;

        await vm.StartCommand.ExecuteAsync(null);

        Directory.Exists(Journal).Should().BeFalse();
        _repo.Count().Should().BeGreaterThan(0);
    }

    [Fact]
    public void Start_NeitherChosen_CannotStart()
    {
        var vm = Make();
        vm.IncludeLog = false;
        vm.IncludeDecodes = false;
        vm.StartCommand.CanExecute(null).Should().BeFalse();
    }

    [Fact]
    public async Task Start_NoSetUpChosen_Asks()
    {
        var vm = Make();
        vm.Sources.Single().IsSelected = false;

        await vm.StartCommand.ExecuteAsync(null);

        vm.Status.Should().Be("Choose at least one WSJT-X to bring in.");
        vm.Running.Should().BeFalse();
    }

    [Fact]
    public async Task Stop_DuringMoveIn_SaysSoAndCarriesOnNextTime()
    {
        WsjtxMoveInViewModel? vm = null;
        vm = Make(onLogChanged: () => vm!.Stop());

        await vm.StartCommand.ExecuteAsync(null);

        vm.Status.Should().Contain("Stopped.");
        Directory.Exists(Journal).Should().BeTrue();
        File.Exists(Path.Combine(Journal, "decodes-2018-12-wsjtx.txt")).Should().BeFalse();

        await vm.StartCommand.ExecuteAsync(null);

        vm.Status.Should().Contain("14 lines added").And.NotContain("Stopped.");
        vm.Status.Should().Contain("0 new contacts");
    }

    [Fact]
    public async Task Start_FileGoneMeanwhile_ReportsWithoutThrowing()
    {
        var vm = Make();
        vm.IncludeLog = false;
        File.Delete(Path.Combine(Data, "ALL.TXT"));

        await vm.StartCommand.ExecuteAsync(null);

        vm.Status.Should().StartWith("Could not finish:");
        vm.Running.Should().BeFalse();
        vm.StartCommand.CanExecute(null).Should().BeTrue();
    }

    [Fact]
    public void Refresh_NothingFound_Says()
    {
        var vm = Make(installs: [new WsjtxInstall("WSJT-X", null, Path.Combine(_dir, "empty"))]);
        vm.HasSources.Should().BeFalse();
        vm.Status.Should().Be("No WSJT-X log or decodes were found on this computer.");
    }

    [Fact]
    public void DecodeLine_UnsupportedAndOtherModes_Listed()
    {
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        var r = new AllTxtImportResult([new AllTxtFileResult("/x/2017-ALL.TXT", 0, 0, 10), new AllTxtFileResult("/x/ALL.TXT", 1200, 30, 5)], true);
        WsjtxMoveInViewModel.DecodeLine("WSJT-X", r).Should().Be(
            "Decodes from WSJT-X: 1,200 lines added. 30 lines for other modes left out. 15 lines in a layout Costas does not read left out. "
            + "Not supported (written by an older WSJT-X): 2017-ALL.TXT.");
    }

    [Fact]
    public void LogLine_Counts() =>
        WsjtxMoveInViewModel.LogLine("WSJT-X", new AdifImportResult(3, 2, 1)).Should().Be("Log from WSJT-X: 3 new contacts, 2 already in your log, 1 skipped.");

    [Theory]
    [InlineData(10, "1 KB")]
    [InlineData(2048, "2 KB")]
    [InlineData(5L * 1024 * 1024, "5 MB")]
    [InlineData(3L * 1024 * 1024 * 1024 / 2, "1.5 GB")]
    public void FormatSize_Units(long bytes, string expected)
    {
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        WsjtxSourceRow.FormatSize(bytes).Should().Be(expected);
    }
}
