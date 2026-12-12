// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.

namespace Ft8Client.App.Services;

/// <summary>How the PTT release on the way out of a crash went.</summary>
internal enum ExitPttReleaseOutcome
{
    /// <summary>No transmitter yet: nothing could have keyed the radio.</summary>
    NoTransmitter,

    /// <summary>Released, or the radio was never keyed.</summary>
    Released,

    /// <summary>The release failed; see <see cref="ExitPttReleaseResult.Error"/>.</summary>
    Failed,

    /// <summary>The release did not finish before the deadline.</summary>
    TimedOut,
}

/// <summary>The outcome of <see cref="ExitPttRelease.Run"/>, with the error when it failed.</summary>
internal readonly record struct ExitPttReleaseResult(ExitPttReleaseOutcome Outcome, Exception? Error = null);

/// <summary>
/// Releases PTT when Costas is about to end on an error nothing caught, within a deadline. The release runs on a
/// thread-pool thread, never on the calling one: that is often the UI thread, blocked here until the process ends, and a
/// release whose next step was queued to it would never finish (Sentry COSTAS-F: "did not finish in 3 s").
/// </summary>
internal static class ExitPttRelease
{
    /// <summary>How long the process waits for the radio before it ends anyway.</summary>
    public static readonly TimeSpan Deadline = TimeSpan.FromSeconds(3);

    /// <summary>
    /// Runs <paramref name="release"/> (null when there is no transmitter) and waits up to <paramref name="deadline"/>
    /// for it. The token it is given is cancelled at the deadline. Never throws.
    /// </summary>
    public static ExitPttReleaseResult Run(Func<CancellationToken, Task>? release, TimeSpan deadline)
    {
        if (release is null) return new(ExitPttReleaseOutcome.NoTransmitter);
        using var cts = new CancellationTokenSource(deadline);
        var token = cts.Token;
        var task = Task.Run(() => release(token), CancellationToken.None);
        try
        {
            if (task.Wait(deadline)) return new(ExitPttReleaseOutcome.Released);
            // The wait can end a moment before the source's own timer: tell the release to stop before it is disposed.
            cts.Cancel();
            return new(ExitPttReleaseOutcome.TimedOut);
        }
        catch (AggregateException ex)
        {
            var error = ex.InnerExceptions.Count == 1 ? ex.InnerExceptions[0] : ex;
            // Cancelled by the deadline: it ran out of time, whatever the release threw on the way out.
            return error is OperationCanceledException && token.IsCancellationRequested
                ? new(ExitPttReleaseOutcome.TimedOut)
                : new(ExitPttReleaseOutcome.Failed, error);
        }
    }
}
