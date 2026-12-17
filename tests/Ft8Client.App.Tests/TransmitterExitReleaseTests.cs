// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.

using Ft8Client.App.Engine;
using Ft8Client.Audio.Backends;
using Ft8Client.Audio.Timing;
using Ft8Client.Core;
using Ft8Client.Core.Contacts;
using Ft8Client.Core.Time;
using Ft8Client.Core.Transmit;
using Ft8Client.Data.Reference;
using Ft8Client.Rig;

namespace Ft8Client.App.Tests;

/// <summary>The PTT release when Costas is about to end on an error nothing caught (Sentry COSTAS-F).</summary>
public sealed class TransmitterExitReleaseTests
{
    private static readonly DateTime Slot = new(2026, 1, 4, 2, 54, 0, DateTimeKind.Utc);

    private static TxGuardInput Guard() => new("20m", 14_074_000, null, 2.0, null, true);

    private sealed class Station
    {
        public readonly ManualClock Clock = new(Slot.AddSeconds(-1));
        public readonly SimulatedRig Radio;
        public readonly IAudioOutput Out;
        public readonly Transmitter Tx;
        public readonly SlotClock Slots;
        public int Events;

        public Station(Func<SimulatedRig, IRig>? wrap = null, IAudioOutput? output = null)
        {
            Radio = new SimulatedRig(Clock);
            Out = output ?? new NullAudioOutput { Now = () => Clock.UtcNow };
            Tx = new Transmitter(wrap is null ? Radio : wrap(Radio), Out, Clock, ReferenceData.LoadFrequencies());
            Slots = new SlotClock(Clock, Mode.Ft8);
            Slots.Event += Tx.OnSlotEvent;
            Slots.Poll();
        }

        public void CountEvents()
        {
            Tx.Ended += (_, _) => Events++;
            Tx.StreamEnded += _ => Events++;
            Tx.Fault += _ => Events++;
            Tx.PttChanged += _ => Events++;
        }

        public void Run(TimeSpan d)
        {
            var end = Clock.UtcNow + d;
            while (Clock.UtcNow < end)
            {
                Clock.Advance(TimeSpan.FromMilliseconds(1));
                Slots.Poll();
                Tx.Poll();
            }
        }
    }

    [Fact]
    public async Task ReleaseForExitAsync_DuringTransmission_UnkeysStopsAudioAndRaisesNoEvents()
    {
        var s = new Station();
        s.Tx.Prepare(new TxPlan(Slot, "CQ W7LIT DN40", null, null), Mode.Ft8, 1500, Guard(), out _).Should().NotBeNull();
        s.Run(TimeSpan.FromSeconds(3));
        s.Radio.Ptt.Should().BeTrue();
        s.CountEvents();

        await s.Tx.ReleaseForExitAsync(TestContext.Current.CancellationToken);

        s.Radio.Ptt.Should().BeFalse();
        s.Out.IsPlaying.Should().BeFalse();
        s.Events.Should().Be(0, "nothing that listens will run again, and a listener could hold up the release");
        s.Tx.Transmitting.Should().BeFalse();
    }

    [Fact]
    public async Task ReleaseForExitAsync_TransmissionPlannedForTheNextSlot_NeverKeys()
    {
        var s = new Station();
        s.Tx.Prepare(new TxPlan(Slot, "CQ W7LIT DN40", null, null), Mode.Ft8, 1500, Guard(), out _).Should().NotBeNull();

        await s.Tx.ReleaseForExitAsync(TestContext.Current.CancellationToken);
        s.Run(TimeSpan.FromSeconds(16));

        s.Radio.PttLog.Should().NotContain(e => e.On, "keying planned before the release is refused");
    }

    [Fact]
    public async Task ReleaseForExitAsync_GoesThroughTheRigsExitRelease_NotTheNormalRelease()
    {
        RecordingRig? rig = null;
        var s = new Station(r => rig = new RecordingRig(r));

        await s.Tx.ReleaseForExitAsync(TestContext.Current.CancellationToken);

        rig!.ExitReleases.Should().Be(1);
        rig.NormalReleases.Should().Be(0, "the normal release retries and restarts rigctld, which a crash has no time for");
    }

    [Fact]
    public async Task ReleaseForExitAsync_RigFails_TheCallerSeesTheError()
    {
        var s = new Station(r => new RecordingRig(r) { ExitError = new RigException("rigctld is not running.") });

        var act = () => s.Tx.ReleaseForExitAsync(TestContext.Current.CancellationToken);

        await act.Should().ThrowAsync<RigException>().WithMessage("rigctld is not running.");
    }

    [Fact]
    public async Task ReleaseForExitAsync_AudioOutputThrowsOnStop_StillReleasesPtt()
    {
        var output = new ThrowingOutput();
        var s = new Station(output: output);
        (await s.Tx.TuneAsync(1500, 10, Guard())).Should().BeNull();
        s.Radio.Ptt.Should().BeTrue();

        await s.Tx.ReleaseForExitAsync(TestContext.Current.CancellationToken);

        s.Radio.Ptt.Should().BeFalse();
        output.Stops.Should().Be(1);
    }

    private sealed class RecordingRig(SimulatedRig inner) : IRig
    {
        public int ExitReleases;
        public int NormalReleases;
        public Exception? ExitError { get; init; }

        public Task ReleasePttForExitAsync(CancellationToken ct)
        {
            ExitReleases++;
            return ExitError is null ? inner.SetPttAsync(false, ct) : Task.FromException(ExitError);
        }

        public Task SetPttAsync(bool on, CancellationToken ct)
        {
            if (!on) NormalReleases++;
            return inner.SetPttAsync(on, ct);
        }

        public string Name => inner.Name;
        public event EventHandler<RigFault>? Faulted
        {
            add => inner.Faulted += value;
            remove => inner.Faulted -= value;
        }
        public Task<RigState> GetStateAsync(CancellationToken ct) => inner.GetStateAsync(ct);
        public Task SetFrequencyAsync(long hz, CancellationToken ct) => inner.SetFrequencyAsync(hz, ct);
        public Task SetModeAsync(RigMode mode, CancellationToken ct) => inner.SetModeAsync(mode, ct);
        public Task<TxMeterReading> ReadTxMetersAsync(CancellationToken ct) => inner.ReadTxMetersAsync(ct);
        public Task<bool?> ReadPttAsync(CancellationToken ct) => inner.ReadPttAsync(ct);
        public Task<int?> ReadPowerWattsAsync(CancellationToken ct) => inner.ReadPowerWattsAsync(ct);
        public Task<bool> StartTunerAsync(CancellationToken ct) => inner.StartTunerAsync(ct);
        public Task<double?> ReadPowerLevelAsync(CancellationToken ct) => inner.ReadPowerLevelAsync(ct);
        public Task<bool> SetPowerLevelAsync(double level, CancellationToken ct) => inner.SetPowerLevelAsync(level, ct);
        public Task<bool?> ReadSpeechProcessorAsync(CancellationToken ct) => inner.ReadSpeechProcessorAsync(ct);
        public Task<RigPower?> ReadPowerAsync(CancellationToken ct) => inner.ReadPowerAsync(ct);
        public Task<RigPower?> SetPowerWattsAsync(int watts, CancellationToken ct) => inner.SetPowerWattsAsync(watts, ct);
        public Task<IReadOnlyList<RigControlValue>> ReadControlsAsync(CancellationToken ct) => inner.ReadControlsAsync(ct);
        public Task<bool> SetControlAsync(RigControl control, int value, CancellationToken ct) => inner.SetControlAsync(control, value, ct);
        public Task SetSplitAsync(bool on, long txHz, CancellationToken ct) => inner.SetSplitAsync(on, txHz, ct);

        public Task SetSplitModeAsync(string mode, CancellationToken ct) => inner.SetSplitModeAsync(mode, ct);
        public ValueTask DisposeAsync() => inner.DisposeAsync();
    }

    private sealed class ThrowingOutput : IAudioOutput
    {
        public int Stops;
        public int SampleRate => 48_000;
        public bool IsPlaying { get; private set; }
#pragma warning disable CS0067 // never raised: this output does not fault
        public event EventHandler<string>? Faulted;
#pragma warning restore CS0067
        public void Dispose() { }
        public void Play(float[] samples) => IsPlaying = true;
        public void PlayStream(IAudioStream stream) => IsPlaying = true;

        public void Stop()
        {
            Stops++;
            throw new InvalidOperationException("The device was removed.");
        }
    }
}
