// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.

using Ft8Client.App.Services;
using Ft8Client.Rig;

namespace Ft8Client.App.Tests;

/// <summary>
/// The wait for the PTT release when Costas is about to end on an error nothing caught. Sentry COSTAS-F: the release
/// was waited on from the UI thread, inside a window message, and did not finish.
/// </summary>
public sealed class ExitPttReleaseTests
{
    private static readonly TimeSpan Long = TimeSpan.FromSeconds(30);

    [Fact]
    public void Run_NoTransmitter_NoTransmitter()
    {
        ExitPttRelease.Run(null, Long).Outcome.Should().Be(ExitPttReleaseOutcome.NoTransmitter);
    }

    [Fact]
    public void Run_ReleaseFinishes_Released()
    {
        var calls = 0;
        var result = ExitPttRelease.Run(_ => { calls++; return Task.CompletedTask; }, Long);

        result.Should().Be(new ExitPttReleaseResult(ExitPttReleaseOutcome.Released));
        calls.Should().Be(1);
    }

    [Fact]
    public void Run_ReleaseThrowsAtOnce_FailedWithTheError()
    {
        var error = new RigException("rigctld is not running.");

        var result = ExitPttRelease.Run(_ => throw error, Long);

        result.Outcome.Should().Be(ExitPttReleaseOutcome.Failed);
        result.Error.Should().BeSameAs(error);
    }

    [Fact]
    public void Run_ReleaseFailsLater_FailedWithTheError()
    {
        var error = new RigException("The radio refused 'T' (RPRT -1).");

        var result = ExitPttRelease.Run(async _ => { await Task.Yield(); throw error; }, Long);

        result.Outcome.Should().Be(ExitPttReleaseOutcome.Failed);
        result.Error.Should().BeSameAs(error);
    }

    [Fact]
    public async Task Run_ReleaseNeverFinishes_TimedOutAndItsTokenIsCancelled()
    {
        // Under load the worker can start after Run has already timed out.
        var started = new TaskCompletionSource<CancellationToken>(TaskCreationOptions.RunContinuationsAsynchronously);
        var never = new TaskCompletionSource();

        var result = ExitPttRelease.Run(ct => { started.SetResult(ct); return never.Task; }, TimeSpan.FromMilliseconds(100));

        result.Outcome.Should().Be(ExitPttReleaseOutcome.TimedOut);
        var seen = await started.Task.WaitAsync(Long, TestContext.Current.CancellationToken);
        seen.IsCancellationRequested.Should().BeTrue("a release still running is told to stop");
    }

    [Fact]
    public void Run_ReleaseCancelledByTheDeadline_TimedOutNotFailed()
    {
        var result = ExitPttRelease.Run(ct => Task.Delay(Timeout.Infinite, ct), TimeSpan.FromMilliseconds(100));

        result.Outcome.Should().Be(ExitPttReleaseOutcome.TimedOut);
        result.Error.Should().BeNull();
    }

    [Fact]
    public void Run_ReleaseCancelsItselfBeforeTheDeadline_Failed()
    {
        var result = ExitPttRelease.Run(_ => Task.FromCanceled(new CancellationToken(true)), Long);

        result.Outcome.Should().Be(ExitPttReleaseOutcome.Failed);
        result.Error.Should().BeAssignableTo<OperationCanceledException>();
    }

    [Fact]
    public void Run_CalledOnABlockedUiThread_ReleaseDoesNotNeedThatThread()
    {
        // The caller's thread has a synchronization context (Avalonia's, on the UI thread) and is blocked in Run until
        // it returns. A release that awaits without ConfigureAwait(false) would queue its next step to that context and
        // never finish if it ran there.
        var context = new NeverRunsContext();
        var previous = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(context);
        ExitPttReleaseResult result;
        try
        {
            result = ExitPttRelease.Run(async _ => await Task.Delay(10), Long);
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(previous);
        }

        result.Outcome.Should().Be(ExitPttReleaseOutcome.Released);
        context.Posts.Should().Be(0);
    }

    // A UI thread that is busy for good: work posted to it never runs.
    private sealed class NeverRunsContext : SynchronizationContext
    {
        public int Posts;

        public override void Post(SendOrPostCallback d, object? state) => Interlocked.Increment(ref Posts);

        public override void Send(SendOrPostCallback d, object? state) => Interlocked.Increment(ref Posts);
    }
}
