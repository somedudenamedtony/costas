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
using Ft8Client.Data.Reference;
using Ft8Client.Data.Settings;
using Ft8Client.Rig;

namespace Ft8Client.App.Tests;

/// <summary>
/// Split operation (Settings > Operating > Split operation): the radio is set up ahead of the slot so PTT is on time,
/// never changed while keyed, put back after every over, and never keyed when any of that fails.
/// </summary>
public class SplitOperationTests
{
    private const long Dial = 14_074_000;
    private static readonly DateTime Slot = new(2026, 1, 4, 2, 54, 0, DateTimeKind.Utc);

    private sealed class Station
    {
        public readonly ManualClock Clock = new(Slot.AddSeconds(-1));
        public readonly SimulatedRig Radio;
        public readonly NullAudioOutput Out;
        public readonly Transmitter Tx;
        public readonly SlotClock Slots;
        public readonly List<string> Faults = [];
        public readonly List<(bool On, long Dial, bool Split, int Commands)> PttEdges = [];

        public Station()
        {
            Radio = new SimulatedRig(Clock, Dial);
            Out = new NullAudioOutput { Now = () => Clock.UtcNow };
            Tx = new Transmitter(Radio, Out, Clock, ReferenceData.LoadFrequencies());
            Tx.Fault += f =>
            {
                lock (Faults) Faults.Add(f);
            };
            // What the radio looks like the moment PTT is about to go on (true) or has gone off (false).
            Tx.PttChanged += on =>
            {
                var fail = Radio.FailCommand;
                Radio.FailCommand = null; // the watcher's own read must not fail or count
                var s = Radio.GetStateAsync(CancellationToken.None).Result;
                Radio.FailCommand = fail;
                lock (PttEdges) PttEdges.Add((on, s.FrequencyHz, s.Split, Radio.Commands.Count));
            };
            Slots = new SlotClock(Clock, Mode.Ft8);
            Slots.Event += Tx.OnSlotEvent;
            Slots.Poll();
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

        public PreparedTx? Prepare(string operation, int offsetHz = 500, long dial = Dial, Mode mode = Mode.Ft8)
        {
            var tx = Tx.Prepare(new TxPlan(Slot, "CQ W7LIT DN40", null, null), mode, offsetHz, Guard(operation, dial), out var refusal);
            Refusal = refusal;
            return tx;
        }

        public string? Refusal { get; private set; }

        public RigState State => Radio.GetStateAsync(CancellationToken.None).Result;

        // Commands sent from index on, leaving out the state reads the station's own PTT watcher makes.
        public string[] CommandsFrom(int index)
        {
            lock (Radio.Commands) return [.. Radio.Commands.Skip(index).Where(c => c != "GetState")];
        }
    }

    private static TxGuardInput Guard(string operation, long dial = Dial) =>
        new("20m", dial, 0, 2.0, null, true) { SplitOperation = operation };

    private static async Task Until(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(15);
        while (!condition())
        {
            if (DateTime.UtcNow > deadline) throw new TimeoutException("The condition did not become true.");
            await Task.Delay(10, TestContext.Current.CancellationToken);
        }
    }

    [Theory]
    [InlineData(0, -1500)]
    [InlineData(200, -1500)]
    [InlineData(499, -1500)]
    [InlineData(500, -1000)]
    [InlineData(1499, -500)]
    [InlineData(1500, 0)]
    [InlineData(1999, 0)]
    [InlineData(2799, 1000)]
    [InlineData(3000, 1500)]
    public void ShiftFor_Offset_AudioLandsBetween1500And2000(int offset, int shift)
    {
        SplitPlan.ShiftFor(offset).Should().Be(shift);
        (offset - shift).Should().BeInRange(1500, 1999);
    }

    [Theory]
    [InlineData(null, SplitOperations.None)]
    [InlineData("", SplitOperations.None)]
    [InlineData("rig", SplitOperations.None)]
    [InlineData("Rig", SplitOperations.Rig)]
    [InlineData("Fake It", SplitOperations.FakeIt)]
    [InlineData("None", SplitOperations.None)]
    public void Normalize_StoredValue_OneOfTheThree(string? stored, string expected) =>
        SplitOperations.Normalize(stored).Should().Be(expected);

    [Fact]
    public void None_FullOver_SendsNoSplitCommandsAtAll()
    {
        var s = new Station();
        s.Prepare(SplitOperations.None).Should().NotBeNull();

        s.Run(TimeSpan.FromSeconds(16));

        s.CommandsFrom(0).Should().Equal("SetPtt", "SetPtt");
        s.Out.Played.Single().StartedUtc.Should().BeCloseTo(Slot.AddSeconds(0.5), TimeSpan.FromMilliseconds(2));
        s.Faults.Should().BeEmpty();
    }

    [Fact]
    public void Rig_FullOver_SetUpBeforeTheSlotKeyedOnTimeAndSplitTurnedOffAfter()
    {
        var s = new Station();
        var tx = s.Prepare(SplitOperations.Rig, offsetHz: 500);
        tx.Should().NotBeNull();

        // Set up when prepared, a second before the slot: split on, VFO B on the transmit dial in the receive mode.
        var state = s.State;
        state.Split.Should().BeTrue();
        state.Ptt.Should().BeFalse();
        state.FrequencyHz.Should().Be(Dial, "the receive VFO is not touched");
        s.Radio.TxFrequencyHz.Should().Be(Dial - 1000);
        s.Radio.TxMode.Should().Be("PKTUSB");
        var setUp = s.Radio.Commands.Count;

        s.Run(TimeSpan.FromSeconds(16));

        // Nothing but PTT between the setup and keying, so the over starts exactly when it would without split.
        s.CommandsFrom(setUp).Should().Equal("SetPtt", "SetPtt", "SetSplit");
        s.Out.Played.Single().StartedUtc.Should().BeCloseTo(Slot.AddSeconds(0.5), TimeSpan.FromMilliseconds(2));
        (s.PttEdges[0].On, s.PttEdges[0].Dial, s.PttEdges[0].Split).Should().Be((true, Dial, true));
        s.State.Split.Should().BeFalse();
        s.State.Ptt.Should().BeFalse();
        s.Faults.Should().BeEmpty();
    }

    [Fact]
    public void FakeIt_FullOver_DialMovesJustBeforePttAndComesBackAfter()
    {
        var s = new Station();
        var tx = s.Prepare(SplitOperations.FakeIt, offsetHz: 2799);
        tx.Should().NotBeNull();

        // Only checked when prepared: the dial stays put for receive until PTT is due.
        s.State.FrequencyHz.Should().Be(Dial);
        var prepared = s.Radio.Commands.Count;

        s.Run(TimeSpan.FromSeconds(16));

        s.CommandsFrom(prepared).Should().Equal("SetFrequency", "SetPtt", "SetPtt", "SetFrequency");
        var keyed = s.PttEdges.First(e => e.On);
        keyed.Dial.Should().Be(Dial + 1000, "the radio transmits on the moved dial");
        keyed.Split.Should().BeFalse();
        s.Out.Played.Single().StartedUtc.Should().BeCloseTo(Slot.AddSeconds(0.5), TimeSpan.FromMilliseconds(2));
        s.State.FrequencyHz.Should().Be(Dial);
        s.Faults.Should().BeEmpty();
    }

    [Theory]
    [InlineData(SplitOperations.Rig)]
    [InlineData(SplitOperations.FakeIt)]
    public void Split_Ft4Over_ShiftedAudioAndReceiveStateRestored(string operation)
    {
        var s = new Station();
        s.Prepare(operation, offsetHz: 500, mode: Mode.Ft4).Should().NotBeNull();
        s.Tx.BeginLate(s.Tx.Pending!, TimeSpan.Zero).Should().BeTrue();

        s.Run(TimeSpan.FromSeconds(8));

        s.State.Should().Be(new RigState(Dial, "PKTUSB", false, false));
        s.PttEdges.Should().Contain(e => e.On);
        s.Faults.Should().BeEmpty();
    }

    [Fact]
    public void Rig_SlowRadioFinishesSetupBeforeTheSlot_PttStillOnTime()
    {
        var s = new Station();
        var radioBusy = new TaskCompletionSource();
        s.Radio.SplitGate = radioBusy.Task;
        s.Prepare(SplitOperations.Rig).Should().NotBeNull();
        s.Run(TimeSpan.FromMilliseconds(600)); // the radio takes 600 ms over the split commands

        radioBusy.SetResult();
        s.Run(TimeSpan.FromSeconds(16));

        s.Out.Played.Single().StartedUtc.Should().BeCloseTo(Slot.AddSeconds(0.5), TimeSpan.FromMilliseconds(2));
        s.PttEdges[0].Split.Should().BeTrue();
        s.State.Split.Should().BeFalse();
    }

    [Fact]
    public void Rig_RadioCannotSetTheTransmitMode_NeverKeyedAndSplitTurnedOff()
    {
        var s = new Station();
        s.Radio.SplitModeSupported = false;
        s.Prepare(SplitOperations.Rig).Should().NotBeNull();

        s.Run(TimeSpan.FromSeconds(16));

        s.Radio.PttLog.Should().NotContain(p => p.On);
        s.Out.Played.Should().BeEmpty();
        s.State.Split.Should().BeFalse("split turned on before the mode was refused is turned off again");
        s.Faults.Should().ContainSingle().Which.Should().Contain("split could not be set up").And.Contain("set_split_mode");
    }

    [Theory]
    [InlineData(SplitOperations.Rig, "SetSplit")]
    [InlineData(SplitOperations.Rig, "GetState")]
    [InlineData(SplitOperations.FakeIt, "SetFrequency")]
    [InlineData(SplitOperations.FakeIt, "GetState")]
    public void Split_RadioRefusesASetupCommand_NeverKeyedAndReceiveStateKept(string operation, string failing)
    {
        var s = new Station();
        s.Radio.FailCommand = failing;
        s.Prepare(operation).Should().NotBeNull();

        s.Run(TimeSpan.FromSeconds(16));
        s.Radio.FailCommand = null;

        s.Radio.PttLog.Should().NotContain(p => p.On);
        s.Out.Played.Should().BeEmpty();
        s.State.FrequencyHz.Should().Be(Dial);
        s.Faults.Should().ContainSingle("one failure is reported once").Which.Should().Contain("split");
    }

    [Fact]
    public void Rig_RadioRefusesOnceThenAnswers_SetUpAgainAtTheSlotAndSent()
    {
        var s = new Station();
        s.Radio.FailCommand = "SetSplitMode";
        s.Prepare(SplitOperations.Rig).Should().NotBeNull();
        s.Radio.FailCommand = null;

        s.Run(TimeSpan.FromSeconds(16));

        s.PttEdges.First(e => e.On).Split.Should().BeTrue();
        s.Radio.TxMode.Should().Be("PKTUSB");
        s.Out.Played.Should().ContainSingle();
        s.State.Split.Should().BeFalse();
        s.Faults.Should().BeEmpty();
    }

    [Theory]
    [InlineData(SplitOperations.Rig)]
    [InlineData(SplitOperations.FakeIt)]
    public void Split_RadioAlreadyInSplit_NeverKeyedAndOperatorsSplitLeftAlone(string operation)
    {
        var s = new Station();
        s.Radio.SetSplitByHand(true);
        s.Prepare(operation).Should().NotBeNull();

        s.Run(TimeSpan.FromSeconds(16));

        s.Radio.PttLog.Should().NotContain(p => p.On);
        s.State.Split.Should().BeTrue("Costas only undoes what it set");
        s.State.FrequencyHz.Should().Be(Dial);
        s.Radio.Commands.Should().NotContain(["SetSplit", "SetFrequency"]);
        s.Faults.Should().ContainSingle().Which.Should().Contain("already in split");
    }

    [Theory]
    [InlineData(SplitOperations.Rig)]
    [InlineData(SplitOperations.FakeIt)]
    public async Task Split_DialMovedAfterTheMessageWasPrepared_NeverKeyedAndDialLeftWhereTheOperatorPutIt(string operation)
    {
        var s = new Station();
        await s.Radio.SetFrequencyAsync(14_080_000, TestContext.Current.CancellationToken);
        s.Prepare(operation, dial: Dial).Should().NotBeNull();

        s.Run(TimeSpan.FromSeconds(16));

        s.Radio.PttLog.Should().NotContain(p => p.On);
        s.State.FrequencyHz.Should().Be(14_080_000);
        s.State.Split.Should().BeFalse();
        s.Faults.Should().ContainSingle().Which.Should().Contain("dial moved to 14.08");
    }

    [Fact]
    public async Task Rig_HaltWhileTheRadioIsStillSettingUp_NeverKeyedAndSplitTurnedOff()
    {
        var s = new Station();
        var radioBusy = new TaskCompletionSource();
        s.Radio.SplitGate = radioBusy.Task;
        s.Prepare(SplitOperations.Rig).Should().NotBeNull();

        var halt = s.Tx.HaltAsync();
        radioBusy.SetResult();
        await halt.WaitAsync(TimeSpan.FromSeconds(15), TestContext.Current.CancellationToken);
        s.Run(TimeSpan.FromSeconds(16));

        s.Radio.PttLog.Should().NotContain(p => p.On);
        s.State.Split.Should().BeFalse();
        s.Faults.Should().BeEmpty();
    }

    [Fact]
    public async Task FakeIt_HaltAfterTheChecksButBeforePtt_DialNeverMoves()
    {
        var s = new Station();
        s.Prepare(SplitOperations.FakeIt).Should().NotBeNull();
        s.Run(TimeSpan.FromMilliseconds(500)); // before the PTT mark

        await s.Tx.HaltAsync();
        s.Run(TimeSpan.FromSeconds(16));

        s.Radio.PttLog.Should().NotContain(p => p.On);
        s.Radio.Commands.Should().NotContain("SetFrequency");
        s.State.FrequencyHz.Should().Be(Dial);
    }

    [Theory]
    [InlineData(SplitOperations.Rig, false)]
    [InlineData(SplitOperations.FakeIt, false)]
    [InlineData(SplitOperations.Rig, true)]
    [InlineData(SplitOperations.FakeIt, true)]
    public async Task Split_HaltWhileKeyed_PttReleasedBeforeTheRadioIsPutBack(string operation, bool midAudio)
    {
        var s = new Station();
        s.Prepare(operation).Should().NotBeNull();
        s.Run(TimeSpan.FromSeconds(midAudio ? 5 : 1.35)); // keyed: before the audio, or well into it
        s.Radio.Ptt.Should().BeTrue();
        var keyedAt = s.Radio.Commands.Count;

        await s.Tx.HaltAsync();

        s.CommandsFrom(keyedAt).Should().Equal("SetPtt", operation == SplitOperations.Rig ? "SetSplit" : "SetFrequency");
        s.State.Should().Be(new RigState(Dial, "PKTUSB", false, false));
        s.PttEdges.Last().On.Should().BeFalse();
    }

    [Fact]
    public async Task Rig_TurningSplitOffFails_ReportedAndTheNextTuneTurnsItOffBeforeKeying()
    {
        var s = new Station();
        s.Prepare(SplitOperations.Rig).Should().NotBeNull();
        s.Radio.FailCommand = "SetSplit"; // the setup has run; the next SetSplit is the one after the over
        s.Run(TimeSpan.FromSeconds(16));

        s.State.Split.Should().BeTrue();
        s.State.Ptt.Should().BeFalse();
        s.Faults.Should().ContainSingle().Which.Should().Contain("could not turn split off");
        s.Radio.FailCommand = null; // the radio answers again
        var before = s.Radio.Commands.Count;

        (await s.Tx.TuneAsync(1500, 1, Guard(SplitOperations.None))).Should().BeNull();

        s.CommandsFrom(before).Should().StartWith(["SetSplit", "SetPtt"]);
        s.PttEdges.Last().On.Should().BeTrue();
        s.PttEdges.Last().Split.Should().BeFalse();
    }

    [Fact]
    public async Task Rig_SplitStillCannotBeTurnedOff_TuneRefusedSoNothingGoesOutOnTheWrongVfo()
    {
        var s = new Station();
        s.Prepare(SplitOperations.Rig).Should().NotBeNull();
        s.Radio.FailCommand = "SetSplit"; // and it stays that way
        s.Run(TimeSpan.FromSeconds(16));
        var keys = s.Radio.PttLog.Count(p => p.On);

        var why = await s.Tx.TuneAsync(1500, 1, Guard(SplitOperations.None));

        why.Should().Contain("could not turn split off");
        s.Radio.PttLog.Count(p => p.On).Should().Be(keys, "Tune never keyed");
    }

    [Fact]
    public async Task Rig_PendingMessageCancelled_SplitTurnedOffWithoutKeying()
    {
        var s = new Station();
        s.Prepare(SplitOperations.Rig).Should().NotBeNull();
        s.State.Split.Should().BeTrue();

        s.Tx.CancelPending();

        await Until(() => !s.State.Split);
        s.Radio.PttLog.Should().BeEmpty();
    }

    [Fact]
    public void Rig_SameShiftReplacementBeforeTheSlot_SetUpOnlyOnce()
    {
        var s = new Station();
        s.Prepare(SplitOperations.Rig, offsetHz: 500).Should().NotBeNull();
        var setUp = s.Radio.Commands.Count;

        s.Prepare(SplitOperations.Rig, offsetHz: 700).Should().NotBeNull(); // same 500 Hz band: same transmit dial
        s.Run(TimeSpan.FromSeconds(16));

        s.CommandsFrom(setUp).Should().Equal("SetPtt", "SetPtt", "SetSplit");
    }

    [Fact]
    public void Rig_DifferentShiftReplacementBeforeTheSlot_TransmitDialMovedBeforeKeying()
    {
        var s = new Station();
        s.Prepare(SplitOperations.Rig, offsetHz: 500).Should().NotBeNull();
        s.Prepare(SplitOperations.Rig, offsetHz: 2500).Should().NotBeNull();

        s.Run(TimeSpan.FromSeconds(16));

        s.Radio.TxFrequencyHz.Should().Be(Dial + 1000);
        s.PttEdges[0].Split.Should().BeTrue();
        s.Out.Played.Should().ContainSingle();
        s.Faults.Should().BeEmpty();
    }

    [Fact]
    public void FakeIt_ReplacementNeedingADifferentShiftAfterKeying_CancelledBeforeAudio()
    {
        var s = new Station();
        var tx = s.Prepare(SplitOperations.FakeIt, offsetHz: 500);
        s.Tx.BeginLate(tx!, TimeSpan.FromMilliseconds(200)).Should().BeTrue();
        s.Radio.Ptt.Should().BeTrue();

        s.Prepare(SplitOperations.FakeIt, offsetHz: 2500).Should().BeNull();
        s.Refusal.Should().Contain("Split frequency changed");
        s.Run(TimeSpan.FromSeconds(1));

        s.Out.Played.Should().BeEmpty();
        s.State.Ptt.Should().BeFalse();
        s.State.FrequencyHz.Should().Be(Dial);
    }

    [Fact]
    public void Split_ModesWithoutSlots_IgnoreTheSetting()
    {
        var s = new Station();
        var tx = s.Tx.PrepareWspr(new TxPlan(Slot, "W7LIT DN40 37", null, null), 1500, Guard(SplitOperations.Rig),
            (rate, amp) => new float[rate], out var why);

        why.Should().BeNull();
        tx!.SplitPlan.Should().BeNull();
        s.Radio.Commands.Should().BeEmpty();
    }

    [Fact]
    public void Split_VoxRadio_RefusedBeforeAnythingIsSent()
    {
        var clock = new ManualClock(Slot.AddSeconds(-1));
        var tx = new Transmitter(new VoxRig(Dial), new NullAudioOutput { Now = () => clock.UtcNow }, clock, ReferenceData.LoadFrequencies());

        tx.Prepare(new TxPlan(Slot, "CQ W7LIT DN40", null, null), Mode.Ft8, 500, Guard(SplitOperations.FakeIt), out var why).Should().BeNull();

        why.Should().Contain("requires CAT");
        tx.Pending.Should().BeNull();
    }

    [Fact]
    public void FakeIt_TransmitDial_CountsAsCostasOwnUntilShortlyAfterItIsPutBack()
    {
        var s = new Station();
        s.Prepare(SplitOperations.FakeIt, offsetHz: 500).Should().NotBeNull();
        s.Run(TimeSpan.FromSeconds(2));
        s.Tx.IsTemporaryDial(Dial - 1000).Should().BeTrue();
        s.Tx.IsTemporaryDial(Dial).Should().BeFalse();

        s.Run(TimeSpan.FromSeconds(12.5)); // the over has ended and the dial is back
        s.State.FrequencyHz.Should().Be(Dial);
        s.Tx.IsTemporaryDial(Dial - 1000).Should().BeTrue("a read sent before the dial came back may still arrive");

        s.Run(SplitController.StaleReadWindow);
        s.Tx.IsTemporaryDial(Dial - 1000).Should().BeFalse();
    }
}
