// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.

using FluentAssertions;
using Ft8Client.App.Engine;
using Ft8Client.Audio.Backends;
using Ft8Client.Core;
using Ft8Client.Core.Decoding;
using Ft8Client.Core.Time;
using Ft8Client.Data.Reference;
using Ft8Client.Rig;

namespace Ft8Client.App.Tests;

public class SessionTuneTests
{
    private sealed class NoAudio : ISlotSource
    {
        public void BeginSlot(DateTime slotStartUtc, Mode mode)
        {
        }

        public void CancelSlot()
        {
        }

        public SlotAudio? Cutoff(DateTime slotStartUtc, Mode mode) => null;
    }

    private sealed class NoDecoder : IDecoder
    {
        public Task<DecodeResult> DecodeAsync(SlotAudio slot, DecodeContext ctx, CancellationToken ct) => throw new NotSupportedException();
    }

    private readonly ManualClock _clock = new(new DateTime(2026, 1, 4, 2, 53, 59, DateTimeKind.Utc));
    private readonly SimulatedRig _rig;
    private readonly Transmitter _tx;
    private readonly Session _session;

    public SessionTuneTests()
    {
        var freqs = ReferenceData.LoadFrequencies();
        _rig = new SimulatedRig(_clock);
        _tx = new Transmitter(_rig, new NullAudioOutput { Now = () => _clock.UtcNow }, _clock, freqs);
        _session = new Session(new SessionConfig { MyCall = "W7LIT", MyGrid = "DN40", Band = "20m", Mode = Mode.Ft8 }, new NoDecoder(),
            new NoAudio(), _tx, _clock, ReferenceData.LoadCountries(), freqs);
    }

    [Fact]
    public async Task Split_ReplacementNeedsDifferentShiftAfterKeying_CancelsBeforeAudio()
    {
        var guard = new TxGuardInput("20m", 14_074_000, 0, 2, null, true) { SplitOperation = "Fake It" };
        var tx = _tx.Prepare(new(_clock.UtcNow, "CQ W7LIT DN40", null, null), Mode.Ft8, 500, guard, out _);
        _tx.BeginLate(tx!, TimeSpan.Zero).Should().BeTrue();
        _rig.Ptt.Should().BeTrue();
        _tx.Prepare(tx!.Plan, Mode.Ft8, 2500, guard, out var refusal).Should().BeNull();
        refusal.Should().NotBeNull();
        _tx.Poll();
        _tx.AudioStarted(_clock.UtcNow).Should().BeFalse();
        var state = await _rig.GetStateAsync(TestContext.Current.CancellationToken);
        state.Ptt.Should().BeFalse();
        state.FrequencyHz.Should().Be(14_074_000);
    }

    [Theory]
    [InlineData("Rig")]
    [InlineData("Fake It")]
    public async Task Split_Ft4NormalCompletion_RestoresReceiveState(string operation)
    {
        var ct = TestContext.Current.CancellationToken;
        var guard = new TxGuardInput("20m", 14_074_000, 0, 2, null, true) { SplitOperation = operation };
        var tx = _tx.Prepare(new(_clock.UtcNow, "CQ W7LIT DN40", null, null), Mode.Ft4, 500, guard, out var why);
        why.Should().BeNull();
        _tx.BeginLate(tx!, TimeSpan.Zero).Should().BeTrue();
        _tx.Poll();
        _rig.Ptt.Should().BeTrue();
        _clock.Advance(TimeSpan.FromSeconds(8));
        _tx.Poll();
        var state = await _rig.GetStateAsync(ct);
        state.Ptt.Should().BeFalse();
        state.Split.Should().BeFalse();
        state.FrequencyHz.Should().Be(14_074_000);
    }

    [Fact]
    public async Task Split_DialChangedAfterPreparation_DoesNotKeyOrRetune()
    {
        var ct = TestContext.Current.CancellationToken;
        var guard = new TxGuardInput("20m", 14_074_000, 0, 2, null, true) { SplitOperation = "Fake It" };
        var tx = _tx.Prepare(new(_clock.UtcNow, "CQ W7LIT DN40", null, null), Mode.Ft8, 500, guard, out var why);
        why.Should().BeNull();
        await _rig.SetFrequencyAsync(14_080_000, ct);
        _tx.BeginLate(tx!, TimeSpan.Zero);
        _tx.Poll();
        _rig.PttLog.Should().NotContain(p => p.On);
        (await _rig.GetStateAsync(ct)).FrequencyHz.Should().Be(14_080_000);
    }

    [Theory]
    [InlineData("None", 500, 14074000, false)]
    [InlineData("Fake It", 500, 14073000, false)]
    [InlineData("Fake It", 2799, 14075000, false)]
    [InlineData("Rig", 500, 14074000, true)]
    public async Task Split_WhenKeyed_RestoresOnHalt(string mode, int offset, long dial, bool split)
    {
        var ct = TestContext.Current.CancellationToken;
        var guard = new TxGuardInput("20m", 14_074_000, 0, 2, null, true) { SplitOperation = mode };
        var tx = _tx.Prepare(new(_clock.UtcNow, "CQ W7LIT DN40", null, null), Mode.Ft8, offset, guard, out var why);
        why.Should().BeNull();
        _tx.BeginLate(tx!, TimeSpan.Zero).Should().BeTrue();
        var state = await _rig.GetStateAsync(ct);
        state.Ptt.Should().BeTrue();
        state.FrequencyHz.Should().Be(dial);
        state.Split.Should().Be(split);
        await _tx.HaltAsync();
        state = await _rig.GetStateAsync(ct);
        state.Ptt.Should().BeFalse();
        state.FrequencyHz.Should().Be(14_074_000);
        state.Split.Should().BeFalse();
    }

    [Fact]
    public void SetTxOffset_ManualThenAutomatic_UpdatesSelectionWithoutKeying()
    {
        _session.SetTxOffset(2200);
        _session.Snapshot.TxOffsetHz.Should().Be(2200);
        _session.Snapshot.TxOffsetAuto.Should().BeFalse();

        _session.SetTxOffset(null);
        _session.Snapshot.TxOffsetAuto.Should().BeTrue();
        _session.Snapshot.TxOffsetClear.Should().BeTrue();
        _rig.PttLog.Should().NotContain(p => p.On);
    }

    [Fact]
    public void SetBand_RadioDialGiven_KeepsRadioDial()
    {
        _session.SetBand("40m", Mode.Ft8, 7_080_500);

        _session.Snapshot.Band.Should().Be("40m");
        _session.Snapshot.DialHz.Should().Be(7_080_500);
    }

    [Fact]
    public void SetBand_NoDial_UsesBandFrequency()
    {
        _session.SetBand("40m", Mode.Ft8);

        _session.Snapshot.DialHz.Should().Be(7_074_000);
    }

    [Fact]
    public async Task TuneAsync_Idle_KeysAndShowsTune()
    {
        var why = await _session.TuneAsync(10);

        why.Should().BeNull();
        _rig.Ptt.Should().BeTrue();
        _session.Snapshot.TransmittingMessage.Should().Be(Session.TuneMessage);
    }

    [Fact]
    public async Task TuneAsync_ToneEnds_ReleasesPtt()
    {
        await _session.TuneAsync(2);
        for (var i = 0; i < 300; i++)
        {
            _clock.Advance(TimeSpan.FromMilliseconds(10));
            _tx.Poll();
        }

        _rig.Ptt.Should().BeFalse();
        _tx.Transmitting.Should().BeFalse();
    }

    [Fact]
    public async Task TuneAsync_WhileCallingCq_RefusedWithoutKeying()
    {
        _session.ToggleCq();

        var why = await _session.TuneAsync(10);

        why.Should().NotBeNull();
        _rig.PttLog.Should().NotContain(p => p.On);
    }

    [Fact]
    public async Task TuneAsync_RadioHasTuner_StartsItWithoutKeyingAudio()
    {
        _rig.HasTuner = true;

        var why = await _session.TuneAsync(10);

        why.Should().BeNull();
        _rig.TunerStarts.Should().Be(1);
        _rig.PttLog.Should().NotContain(p => p.On);
        _session.Snapshot.RigTuningUntilUtc.Should().Be(_clock.UtcNow.AddSeconds(10));
    }

    [Fact]
    public async Task TuneAsync_RadioTunerRunning_SecondTuneRefused()
    {
        _rig.HasTuner = true;
        await _session.TuneAsync(10);

        (await _session.TuneAsync(10)).Should().NotBeNull();
        _rig.TunerStarts.Should().Be(1);
    }

    [Fact]
    public async Task HaltAsync_RadioTunerRunning_EndsTuneState()
    {
        _rig.HasTuner = true;
        await _session.TuneAsync(10);

        await _session.HaltAsync();

        _session.Snapshot.RigTuningUntilUtc.Should().BeNull();
    }

    [Fact]
    public async Task TuneAsync_RadioTunerTimeLimit_EndsAfterTenSeconds()
    {
        _rig.HasTuner = true;
        await _session.TuneAsync(10);

        _clock.Advance(TimeSpan.FromSeconds(11));
        _session.Publish();

        _session.Snapshot.RigTuningUntilUtc.Should().BeNull();
        (await _session.TuneAsync(10)).Should().BeNull();
        _rig.TunerStarts.Should().Be(2);
    }

    [Fact]
    public async Task HaltAsync_DuringTune_ReleasesPtt()
    {
        await _session.TuneAsync(10);

        await _session.HaltAsync();

        _rig.Ptt.Should().BeFalse();
        _tx.Transmitting.Should().BeFalse();
    }
}
