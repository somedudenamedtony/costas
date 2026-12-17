// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.


using Ft8Client.App.Services;

namespace Ft8Client.App.Tests;

/// <summary>One copy of Costas per data folder (evaluation B13).</summary>
public class SingleInstanceTests
{
    [Fact]
    public void TryAcquire_SecondCopy_RefusedAndAsksFirstToShow()
    {
        var root = Directory.CreateTempSubdirectory("ft8one").FullName;
        using var first = SingleInstance.TryAcquire(root);
        var shown = new ManualResetEventSlim();
        first!.ShowRequested += shown.Set;

        var second = SingleInstance.TryAcquire(root);

        second.Should().BeNull();
        File.Exists(Path.Combine(root, SingleInstance.ShowFileName)).Should().BeTrue();
        shown.Wait(TimeSpan.FromSeconds(15), TestContext.Current.CancellationToken).Should().BeTrue("the first copy is asked to come to the front");
    }

    [Fact]
    public void TryAcquire_AfterFirstDisposed_Succeeds()
    {
        var root = Directory.CreateTempSubdirectory("ft8one").FullName;
        SingleInstance.TryAcquire(root)!.Dispose();

        using var next = SingleInstance.TryAcquire(root);
        next.Should().NotBeNull("an update starts the new version once the old one has let go");
    }

    [Fact]
    public void TryAcquire_DifferentFolders_BothRun()
    {
        using var a = SingleInstance.TryAcquire(Directory.CreateTempSubdirectory("ft8one").FullName);
        using var b = SingleInstance.TryAcquire(Directory.CreateTempSubdirectory("ft8one").FullName);
        a.Should().NotBeNull();
        b.Should().NotBeNull();
    }

    [Fact]
    public void IsHeld_RunningCopy_True()
    {
        var root = Directory.CreateTempSubdirectory("ft8one").FullName;
        using var running = SingleInstance.TryAcquire(root);

        SingleInstance.IsHeld(root).Should().BeTrue();
    }

    [Fact]
    public void IsHeld_CopyClosed_False()
    {
        var root = Directory.CreateTempSubdirectory("ft8one").FullName;
        SingleInstance.TryAcquire(root)!.Dispose();

        SingleInstance.IsHeld(root).Should().BeFalse("the lock file stays behind, but nobody holds it");
    }

    [Fact]
    public void IsHeld_NeverRunOrNoFolder_False()
    {
        SingleInstance.IsHeld(Directory.CreateTempSubdirectory("ft8one").FullName).Should().BeFalse();
        SingleInstance.IsHeld(Path.Combine(Path.GetTempPath(), "costas-none-" + Guid.NewGuid().ToString("N"))).Should().BeFalse();
    }

    [Fact]
    public async Task QuitRequested_AnotherWindowAsks_RaisedWithTheRequestId()
    {
        var root = Directory.CreateTempSubdirectory("ft8one").FullName;
        using var running = SingleInstance.TryAcquire(root);
        var asked = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        running!.QuitRequested += id => asked.TrySetResult(id);

        File.WriteAllText(Path.Combine(root, SingleInstance.QuitFileName), "abc123");

        (await asked.Task.WaitAsync(TimeSpan.FromSeconds(15), TestContext.Current.CancellationToken)).Should().Be("abc123");
    }

    [Fact]
    public void AnswerQuit_Busy_WritesTheIdAndBusy()
    {
        var root = Directory.CreateTempSubdirectory("ft8one").FullName;
        using var running = SingleInstance.TryAcquire(root);

        running!.AnswerQuit("abc123", closing: false);

        File.ReadAllText(Path.Combine(root, SingleInstance.QuitReplyFileName)).Should().Be("abc123 busy");
    }

    [Fact]
    public void AnswerQuit_Closing_WritesTheIdAndClosing()
    {
        var root = Directory.CreateTempSubdirectory("ft8one").FullName;
        using var running = SingleInstance.TryAcquire(root);

        running!.AnswerQuit("abc123", closing: true);

        File.ReadAllText(Path.Combine(root, SingleInstance.QuitReplyFileName)).Should().Be("abc123 closing");
    }

    [Fact]
    public void TryAcquire_RequestLeftFromBefore_Cleared()
    {
        var root = Directory.CreateTempSubdirectory("ft8one").FullName;
        File.WriteAllText(Path.Combine(root, SingleInstance.QuitFileName), "old");
        File.WriteAllText(Path.Combine(root, SingleInstance.QuitReplyFileName), "old busy");

        using var running = SingleInstance.TryAcquire(root);

        File.Exists(Path.Combine(root, SingleInstance.QuitFileName)).Should().BeFalse("an old request must not close a new copy");
        File.Exists(Path.Combine(root, SingleInstance.QuitReplyFileName)).Should().BeFalse();
    }

    [Fact]
    public void AskToShow_RunningCopy_ShowRequested()
    {
        var root = Directory.CreateTempSubdirectory("ft8one").FullName;
        using var running = SingleInstance.TryAcquire(root);
        var shown = new ManualResetEventSlim();
        running!.ShowRequested += shown.Set;

        SingleInstance.AskToShow(root);

        shown.Wait(TimeSpan.FromSeconds(15), TestContext.Current.CancellationToken).Should().BeTrue();
    }

    [Fact]
    public void AskToShow_NoFolder_DoesNotThrow()
    {
        var act = () => SingleInstance.AskToShow(Path.Combine(Path.GetTempPath(), "costas-none-" + Guid.NewGuid().ToString("N")));
        act.Should().NotThrow();
    }
}
