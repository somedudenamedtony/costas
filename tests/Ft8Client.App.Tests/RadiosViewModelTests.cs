// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.
using Ft8Client.App.Services;
using Ft8Client.App.ViewModels;
using Ft8Client.Data;
using Ft8Client.Data.Radios;
using Ft8Client.Data.Secrets;
using Ft8Client.Data.Settings;

namespace Ft8Client.App.Tests;

public sealed class RadiosViewModelTests : IDisposable
{
    private readonly string _base = Directory.CreateTempSubdirectory("costas-radiosvm-").FullName;
    private readonly InMemorySecretStore _all = new();
    private readonly List<string?> _opened = [];
    private readonly List<SingleInstance> _running = [];
    private bool _openWorks = true;

    public void Dispose()
    {
        foreach (var r in _running) r.Dispose();
        Directory.Delete(_base, true);
    }

    private RadioFolders Folders => new(_base);

    private static AppSettings Mine()
    {
        var s = new AppSettings();
        s.Profile.Callsign = "W7LIT";
        s.Profile.Rig.Model = 3073;
        return s;
    }

    private RadiosViewModel Vm(string? self = null) =>
        new(Folders, self, Mine, self is null ? _all : new RadioSecretStore(_all, self), _all, r =>
        {
            _opened.Add(r);
            return _openWorks;
        });

    [Fact]
    public void Rows_OnlyTheMainRadio_ItIsThisWindow()
    {
        var vm = Vm();

        vm.Rows.Should().ContainSingle();
        vm.Rows[0].Name.Should().Be("Main radio");
        vm.Rows[0].IsThis.Should().BeTrue();
        vm.Rows[0].HasAction.Should().BeFalse();
        vm.Rows[0].State.Should().Be("This window");
    }

    [Fact]
    public void Rows_OtherRadios_RunningOrClosed()
    {
        RadioMaker.Create(Folders, "IC-705");
        RadioMaker.Create(Folders, "IC-9700");
        _running.Add(SingleInstance.TryAcquire(Folders.RootFor("IC-9700"))!);

        var vm = Vm("IC-705");

        vm.Rows.Select(r => r.Name).Should().Equal("Main radio", "IC-705", "IC-9700");
        vm.Rows[0].State.Should().Be("Closed");
        vm.Rows[0].Action.Should().Be("Open");
        vm.Rows[1].State.Should().Be("This window");
        vm.Rows[2].State.Should().Be("Running");
        vm.Rows[2].Action.Should().Be("Show");
    }

    [Fact]
    public void Create_GoodName_MadeFromThisWindowAndOpened()
    {
        _all.Set(SecretNames.QrzUsername, "w7lit");
        var vm = Vm();
        vm.NewName = " IC-9700 ";

        vm.Create();

        vm.Problem.Should().BeEmpty();
        vm.Done.Should().Contain("IC-9700");
        vm.NewName.Should().BeEmpty();
        _opened.Should().Equal("IC-9700");
        var s = new SettingsStore(new AppPaths(Folders.RootFor("IC-9700")).Settings).Load();
        s.Profile.Callsign.Should().Be("W7LIT");
        s.Profile.Rig.Model.Should().BeNull();
        new RadioSecretStore(_all, "IC-9700").Get(SecretNames.QrzUsername).Should().Be("w7lit");
        vm.Rows.Should().HaveCount(2);
    }

    [Fact]
    public void Create_Fresh_NothingCopied()
    {
        _all.Set(SecretNames.QrzUsername, "w7lit");
        var vm = Vm();
        vm.NewName = "IC-9700";
        vm.CopyFromThis = false;

        vm.Create();

        new SettingsStore(new AppPaths(Folders.RootFor("IC-9700")).Settings).Load().Profile.Callsign.Should().BeEmpty();
        new RadioSecretStore(_all, "IC-9700").Get(SecretNames.QrzUsername).Should().BeNull();
    }

    [Theory]
    [InlineData("", "Type a name")]
    [InlineData("a/b", "Use only letters")]
    [InlineData(" .x", "cannot start or end")]
    [InlineData("COM1", "keeps that name")]
    [InlineData("abcdefghijklmnopqrstuvwxyz0123456789", "at most 32")]
    public void Create_NameNotAllowed_SaysWhyAndMakesNothing(string name, string why)
    {
        var vm = Vm();
        vm.NewName = name;

        vm.Create();

        vm.Problem.Should().Contain(why);
        _opened.Should().BeEmpty();
        Folders.List().Should().BeEmpty();
    }

    [Fact]
    public void Create_NameTaken_SaysSo()
    {
        RadioMaker.Create(Folders, "IC-9700");
        var vm = Vm();
        vm.NewName = "ic-9700";

        vm.Create();

        vm.Problem.Should().Be("There is already a radio called IC-9700.");
        _opened.Should().BeEmpty();
    }

    [Fact]
    public void Create_WindowWillNotStart_SaysSoButKeepsTheRadio()
    {
        _openWorks = false;
        var vm = Vm();
        vm.NewName = "IC-9700";

        vm.Create();

        vm.Problem.Should().Contain("Could not start Costas for IC-9700");
        Folders.List().Should().Equal("IC-9700");
    }

    [Fact]
    public void OpenRadio_Closed_StartsIt()
    {
        RadioMaker.Create(Folders, "IC-9700");
        var vm = Vm();

        vm.OpenRadio(vm.Rows[1]);

        _opened.Should().Equal("IC-9700");
        vm.Done.Should().Contain("IC-9700");
    }

    [Fact]
    public void OpenRadio_AlreadyRunning_BringsItForwardInstead()
    {
        RadioMaker.Create(Folders, "IC-9700");
        var running = SingleInstance.TryAcquire(Folders.RootFor("IC-9700"))!;
        _running.Add(running);
        var shown = new ManualResetEventSlim();
        running.ShowRequested += shown.Set;
        var vm = Vm();

        vm.OpenRadio(vm.Rows[1]);

        _opened.Should().BeEmpty("a second copy on one folder would only bring the first forward anyway");
        shown.Wait(TimeSpan.FromSeconds(15), TestContext.Current.CancellationToken).Should().BeTrue();
    }

    [Fact]
    public void OpenRadio_ThisWindow_Nothing()
    {
        var vm = Vm();

        vm.OpenRadio(vm.Rows[0]);

        _opened.Should().BeEmpty();
    }
}
