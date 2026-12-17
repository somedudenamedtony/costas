// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.
using Ft8Client.App.Services;
using Ft8Client.Data.Radios;

namespace Ft8Client.App.Tests;

/// <summary>Other radio windows close before an update and open again after it.</summary>
public sealed class UpdateHandOffTests : IDisposable
{
    private readonly string _base = Directory.CreateTempSubdirectory("costas-handoff-").FullName;
    private readonly List<SingleInstance> _running = [];
    private readonly List<string?> _opened = [];

    public void Dispose()
    {
        foreach (var r in _running) r.Dispose();
        Directory.Delete(_base, true);
    }

    private RadioFolders Folders => new(_base);

    private UpdateHandOff HandOff(string? self, TimeSpan? wait = null) =>
        new(Folders, Folders.RootFor(self), TimeProvider.System, r => { lock (_opened) _opened.Add(r); }, wait ?? TimeSpan.FromSeconds(20));

    // A window for the radio that answers a request to close as told: "closing" (and lets go), "busy", or not at all.
    private SingleInstance Window(string? radio, string? answer)
    {
        var root = Folders.RootFor(radio);
        Directory.CreateDirectory(root);
        var w = SingleInstance.TryAcquire(root) ?? throw new InvalidOperationException("already held");
        _running.Add(w);
        var done = 0;
        w.QuitRequested += id =>
        {
            if (answer is null || Interlocked.Exchange(ref done, 1) != 0) return;
            w.AnswerQuit(id, closing: answer == SingleInstance.Closing);
            if (answer == SingleInstance.Closing) w.Dispose();
        };
        return w;
    }

    [Fact]
    public async Task CloseOthersAsync_NoOtherWindows_GoesAhead()
    {
        Window("IC-9700", null);

        var h = HandOff("IC-9700");

        (await h.CloseOthersAsync(TestContext.Current.CancellationToken)).Should().BeNull();
        h.Closed.Should().BeEmpty();
        File.Exists(Path.Combine(Folders.RootFor("IC-9700"), SingleInstance.QuitFileName)).Should().BeFalse("a window never asks itself to close");
    }

    [Fact]
    public async Task CloseOthersAsync_RadioFolderNotRunning_NotAsked()
    {
        Directory.CreateDirectory(Folders.RootFor("IC-705"));
        SingleInstance.TryAcquire(Folders.RootFor("IC-705"))!.Dispose();

        (await HandOff(null).CloseOthersAsync(TestContext.Current.CancellationToken)).Should().BeNull();

        File.Exists(Path.Combine(Folders.RootFor("IC-705"), SingleInstance.QuitFileName)).Should().BeFalse();
    }

    [Fact]
    public async Task CloseOthersAsync_OtherWindowCloses_GoesAheadAndRemembersIt()
    {
        Window(null, SingleInstance.Closing);
        Window("IC-9700", null);
        var h = HandOff("IC-9700");

        var blocked = await h.CloseOthersAsync(TestContext.Current.CancellationToken);
        h.SaveReopenList();

        blocked.Should().BeNull();
        h.Closed.Should().Equal([null]);
        _opened.Should().BeEmpty("they open again after the update, not before");
        RadioReopenList.Take(_base, "IC-9700", DateTime.UtcNow).Should().Equal([null]);
    }

    [Fact]
    public async Task CloseOthersAsync_OtherWindowOnTheAir_UpdateWaitsAndSaysWhich()
    {
        Window("IC-9700", SingleInstance.Busy);
        var h = HandOff(null);

        var blocked = await h.CloseOthersAsync(TestContext.Current.CancellationToken);

        blocked.Should().Contain("radio IC-9700").And.Contain("on the air");
        h.Closed.Should().BeEmpty();
        SingleInstance.IsHeld(Folders.RootFor("IC-9700")).Should().BeTrue("a window on the air is never closed");
    }

    [Fact]
    public async Task CloseOthersAsync_OneClosesOneOnTheAir_TheClosedOneOpensAgainAtOnce()
    {
        Window(null, SingleInstance.Closing);
        Window("IC-705", SingleInstance.Busy);
        Window("IC-9700", null);
        var h = HandOff("IC-9700");

        var blocked = await h.CloseOthersAsync(TestContext.Current.CancellationToken);

        blocked.Should().Contain("radio IC-705");
        _opened.Should().Equal([null], "the update is not happening, so the main radio comes back now");
        h.Closed.Should().BeEmpty();
        File.Exists(Path.Combine(_base, RadioReopenList.FileName)).Should().BeFalse();
    }

    [Fact]
    public async Task CloseOthersAsync_WindowDoesNotAnswer_GivesUpAndSaysSo()
    {
        Window("IC-9700", null);
        var h = HandOff(null, TimeSpan.FromMilliseconds(500));

        var blocked = await h.CloseOthersAsync(TestContext.Current.CancellationToken);

        blocked.Should().Contain("radio IC-9700").And.Contain("did not close");
    }

    [Fact]
    public async Task CloseOthersAsync_MainWindowOnTheAir_NamesTheMainRadio()
    {
        Window(null, SingleInstance.Busy);

        var blocked = await HandOff("IC-9700").CloseOthersAsync(TestContext.Current.CancellationToken);

        blocked.Should().Contain("the main radio");
    }

    [Fact]
    public async Task Undo_AfterOthersClosed_OpensThemAndForgetsTheList()
    {
        Window(null, SingleInstance.Closing);
        Window("IC-705", SingleInstance.Closing);
        var h = HandOff("IC-9700");
        await h.CloseOthersAsync(TestContext.Current.CancellationToken);
        h.SaveReopenList();

        h.Undo();

        _opened.Should().BeEquivalentTo(new string?[] { null, "IC-705" });
        h.Closed.Should().BeEmpty();
        RadioReopenList.Take(_base, "IC-9700", DateTime.UtcNow).Should().BeEmpty();
    }

    private Ft8Client.App.ViewModels.UpdateBarViewModel Bar(out UpdateService updates)
    {
        var s = new Ft8Client.Data.Settings.AppSettings();
        s.Updates.CheckEnabled = false;
        var settings = new AppSettingsAccessor(new Ft8Client.Data.Settings.SettingsStore(Path.Combine(_base, "settings.json")), s);
        updates = new UpdateService(settings, Path.Combine(_base, "downloads"), Path.Combine(_base, "logs"));
        return new Ft8Client.App.ViewModels.UpdateBarViewModel(updates, () => false, () => { });
    }

    [Fact]
    public async Task HandOffAsync_OtherWindowOnTheAir_BarSaysWhyAndUpdateWaits()
    {
        Window("IC-9700", SingleInstance.Busy);
        var bar = Bar(out var updates);
        using var _ = updates;

        var go = await bar.HandOffAsync(HandOff(null));

        go.Should().BeFalse();
        bar.Detail.Should().Contain("radio IC-9700").And.Contain("on the air");
    }

    [Fact]
    public async Task HandOffAsync_OtherWindowCloses_GoesAheadWithTheReopenListSaved()
    {
        Window("IC-9700", SingleInstance.Closing);
        var bar = Bar(out var updates);
        using var _ = updates;

        var go = await bar.HandOffAsync(HandOff(null));

        go.Should().BeTrue();
        RadioReopenList.Take(_base, null, DateTime.UtcNow).Should().Equal("IC-9700");
    }

    [Fact]
    public async Task HandOffAsync_NoHandOff_GoesAhead()
    {
        var bar = Bar(out var updates);
        using var _ = updates;

        (await bar.HandOffAsync(null)).Should().BeTrue();
    }
}
