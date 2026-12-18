// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.

using Ft8Client.App.Localization;
using Ft8Client.Core.Bands;
using Ft8Client.Core.Time;
using Ft8Client.Rig;

namespace Ft8Client.App.Engine;

/// <summary>
/// The radio side of split operation for <see cref="Transmitter"/>. Every split command runs in one queue, so the setup
/// for the next transmission never overtakes the undoing of the last. Nothing here keys the radio, and the transmitter
/// asks for split to be undone only after PTT has been released, so the VFOs never change while the radio is keyed.
/// <para>
/// To keep each over on time, the slow part runs as soon as a transmission is prepared, not when PTT is due
/// (<see cref="Warm"/>): the radio's state is read to check that it is not keyed, not in split and still on the dial
/// the message was prepared at, and for Rig split the second VFO gets the transmit dial and the receive VFO's mode.
/// Just before PTT (<see cref="ReadyForKeyAsync"/>) Rig split needs nothing more, and Fake It sends one command, the
/// move to the transmit dial. After the over, split is turned off or the dial put back (<see cref="Restore"/>).
/// </para>
/// </summary>
internal sealed class SplitController(IClock clock)
{
    /// <summary>How long one setup or undo may take before it counts as failed.</summary>
    public static readonly TimeSpan CommandLimit = TimeSpan.FromSeconds(5);

    /// <summary>How long after Fake It puts the dial back a read of the transmit dial still counts as Costas's own.</summary>
    public static readonly TimeSpan StaleReadWindow = TimeSpan.FromSeconds(3);

    private readonly object _gate = new();
    private Task _queue = Task.CompletedTask;
    private SplitPlan? _applied; // what Costas has changed on the radio and not yet undone
    private (IRig Radio, SplitPlan Plan, Task<string?> Ready)? _warmed;
    private (long Hz, DateTime UntilUtc)? _restored;

    /// <summary>True while something Costas set for split may still be on the radio.</summary>
    public bool Applied
    {
        get { lock (_gate) return _applied is not null; }
    }

    /// <summary>
    /// True when <paramref name="hz"/> is the dial Fake It moved the radio to (or put it back from a moment ago), so a
    /// read of it is not the operator turning the dial.
    /// </summary>
    public bool IsTemporaryDial(long hz)
    {
        lock (_gate)
        {
            return (_applied is { Rig: false } a && a.ShiftHz != 0 && hz == a.TxDialHz)
                || (_restored is { } r && r.Hz == hz && clock.UtcNow < r.UntilUtc);
        }
    }

    /// <summary>
    /// Starts checking the radio, and for Rig split setting it up, for a transmission just prepared. A second call for the
    /// same radio and plan returns the same task, unless that one failed or split has been undone since. The task's
    /// result is null when the radio is ready, otherwise why not; it never throws.
    /// </summary>
    public Task<string?> Warm(IRig radio, SplitPlan plan)
    {
        lock (_gate)
        {
            if (_warmed is { } w && ReferenceEquals(w.Radio, radio) && w.Plan == plan
                && !(w.Ready.IsCompletedSuccessfully && w.Ready.Result is not null))
                return w.Ready;
        }
        return Enqueue(() => SetUpAsync(radio, plan), ready => _warmed = (radio, plan, ready));
    }

    /// <summary>
    /// Readies the radio just before PTT goes on. Without a plan (a message sent without split, a Tune tone, a PSK or
    /// RTTY over) it makes sure nothing Costas set for split is still on the radio, which costs nothing when nothing is.
    /// For Rig split it waits for the setup <see cref="Warm"/> started (starting one if there is none). For Fake It it
    /// waits for the checks, then moves the dial to the transmit dial, unless <paramref name="stillWanted"/> says the
    /// transmission has been halted since. Returns null when the radio can be keyed, otherwise why not. Never throws.
    /// </summary>
    public Task<string?> ReadyForKeyAsync(IRig radio, SplitPlan? plan, Func<bool> stillWanted)
    {
        if (plan is { } p) return ReadySplitAsync(radio, p, stillWanted);
        lock (_gate)
        {
            if (_applied is null && _queue.IsCompleted) return Task.FromResult<string?>(null);
        }
        return Enqueue(() => UndoWithinLimitAsync(radio, CancellationToken.None));
    }

    /// <summary>
    /// Undoes what Costas set on the radio for split (turns split off, or puts Fake It's dial back), after whatever is
    /// already queued. Call only once PTT has been released. The result is null when nothing is left to undo,
    /// otherwise why it could not be undone; what was not undone is tried again before the next transmission.
    /// </summary>
    public Task<string?> Restore(IRig radio, CancellationToken ct = default)
    {
        lock (_gate)
        {
            _warmed = null;
            if (_applied is null && _queue.IsCompleted) return Task.FromResult<string?>(null);
        }
        return Enqueue(() => UndoWithinLimitAsync(radio, ct));
    }

    private async Task<string?> ReadySplitAsync(IRig radio, SplitPlan plan, Func<bool> stillWanted)
    {
        // A setup undone after it was made (a replaced message, say) is made again, once.
        for (var attempt = 0; attempt < 2; attempt++)
        {
            if (await Warm(radio, plan).ConfigureAwait(false) is { } why) return why;
            if (!plan.Rig) break;
            lock (_gate)
            {
                if (_applied == plan) return null;
            }
        }
        if (plan.Rig) return NotSetUp(Loc.T("it was turned off again before transmitting"));
        if (plan.ShiftHz == 0) return null;
        return await Enqueue(async () =>
        {
            if (!stillWanted()) return Loc.T("Transmission halted.");
            using var limit = new CancellationTokenSource(Transmitter.PttConfirmLimit);
            try
            {
                lock (_gate) _applied = plan; // the radio may have moved even if the command then fails
                await radio.SetFrequencyAsync(plan.TxDialHz, limit.Token).ConfigureAwait(false);
                return null;
            }
            catch (Exception ex)
            {
                return NotSetUp(Detail(ex));
            }
        }).ConfigureAwait(false);
    }

    private async Task<string?> SetUpAsync(IRig radio, SplitPlan plan)
    {
        using var limit = new CancellationTokenSource(CommandLimit);
        try
        {
            // What could not be undone before is undone first, so the checks see the radio as the operator left it.
            if (await UndoAsync(radio, limit.Token).ConfigureAwait(false) is { } stuck) return stuck;
            var state = await radio.GetStateAsync(limit.Token).ConfigureAwait(false);
            if (state.Ptt) return Loc.T("Not sent: the radio is already transmitting, so split cannot be set up.");
            if (state.Split)
                return Loc.T("Not sent: the radio is already in split. Turn split off on the radio: Costas turns it on for each transmission itself.");
            if (state.FrequencyHz != plan.DialHz)
                return Loc.F("Not sent: the dial moved to {0} MHz after the message was prepared.", DialText.Mhz(state.FrequencyHz));
            if (!plan.Rig) return null; // Fake It moves the dial only when PTT is due, so receive is not disturbed
            if (string.IsNullOrWhiteSpace(state.Mode) || state.Mode == "?")
                return Loc.T("Not sent: the radio did not say which mode it is in, so the transmit VFO cannot be set to match.");
            lock (_gate) _applied = plan; // the radio may change from the first command on, even if a later one fails
            await radio.SetSplitAsync(true, plan.TxDialHz, limit.Token).ConfigureAwait(false);
            // Without this the radio transmits in whatever mode the second VFO was last left in: voice, LSB, CW or FM.
            await radio.SetSplitModeAsync(state.Mode, limit.Token).ConfigureAwait(false);
            return null;
        }
        catch (Exception ex)
        {
            return NotSetUp(Detail(ex));
        }
    }

    private async Task<string?> UndoWithinLimitAsync(IRig radio, CancellationToken ct)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(CommandLimit);
        return await UndoAsync(radio, limit.Token).ConfigureAwait(false);
    }

    // In the queue only. Undoes the applied plan on the radio in use now, which after a reconnect is a new link to it.
    private async Task<string?> UndoAsync(IRig radio, CancellationToken ct)
    {
        SplitPlan plan;
        lock (_gate)
        {
            if (_applied is not { } a) return null;
            plan = a;
        }
        try
        {
            if (plan.Rig)
            {
                await radio.SetSplitAsync(false, 0, ct).ConfigureAwait(false);
            }
            else if (plan.ShiftHz != 0 && await radio.GetFrequencyAsync(ct).ConfigureAwait(false) == plan.TxDialHz)
            {
                // Only from where Costas moved it: a dial the operator has turned since is theirs.
                await radio.SetFrequencyAsync(plan.DialHz, ct).ConfigureAwait(false);
                lock (_gate) _restored = (plan.TxDialHz, clock.UtcNow + StaleReadWindow);
            }
            lock (_gate)
            {
                if (_applied == plan) _applied = null;
            }
            return null;
        }
        catch (Exception ex)
        {
            return Loc.F("Costas could not turn split off or put the dial back ({0}). Check the radio's split and dial before transmitting again.", Detail(ex));
        }
    }

    // Runs step after everything already queued, outside the lock. With a radio that answers at once (a simulated one)
    // it all runs before this returns. Steps never throw; one that did would not stop the queue. queued runs under the
    // lock with the step's result task, so it can be recorded in the same moment it joins the queue.
    private Task<string?> Enqueue(Func<Task<string?>> step, Action<Task<string?>>? queued = null)
    {
        var result = new TaskCompletionSource<string?>();
        Task previous;
        lock (_gate)
        {
            previous = _queue;
            _queue = result.Task;
            queued?.Invoke(result.Task);
        }
        _ = RunAsync(previous, step, result);
        return result.Task;
    }

    private static async Task RunAsync(Task previous, Func<Task<string?>> step, TaskCompletionSource<string?> result)
    {
        await previous.ConfigureAwait(false); // the queue's tasks never fault
        string? why;
        try
        {
            why = await step().ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            why = NotSetUp(Detail(ex));
        }
        result.SetResult(why);
    }

    private static string NotSetUp(string detail) => Loc.F("Not sent: split could not be set up ({0}).", detail);

    private static string Detail(Exception ex) =>
        ex is OperationCanceledException ? Loc.T("the radio did not answer in time") : ex.Message;
}
