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
using Ft8Client.Core.Decoding;
using Ft8Client.Core.Time;
using Ft8Client.Data.Reference;
using Ft8Client.Rig;

namespace Ft8Client.App.Tests;

/// <summary>Call next (owner request 2026-12-29): a station queued during a contact is called once the contact is over.</summary>
public class CallNextSessionTests
{
    // Even slots are ZL2RPA's; I send in the odd ones.
    private static readonly DateTime T0 = new(2026, 1, 4, 2, 54, 0, DateTimeKind.Utc);

    private static DateTime Slot(int n) => T0.AddSeconds(15 * n);

    private sealed class Rig
    {
        public readonly ManualClock Clock = new(T0.AddSeconds(-1));
        public readonly ScriptDecoder Decoder = new();
        public readonly Transmitter Tx;
        public readonly Session Session;
        public readonly SlotClock Slots;
        public readonly List<string> Sent = [];

        public Rig()
        {
            var freqs = ReferenceData.LoadFrequencies();
            Tx = new Transmitter(new SimulatedRig(Clock), new NullAudioOutput { Now = () => Clock.UtcNow }, Clock, freqs);
            var config = new SessionConfig { MyCall = "W7LIT", MyGrid = "DN40", FixedTxOffsetHz = 1500 };
            Session = new Session(config, Decoder, new SilentSource(), Tx, Clock, ReferenceData.LoadCountries(), freqs);
            Session.Transmitting += (tx, _) => Sent.Add(tx.Plan.Message);
            Slots = new SlotClock(Clock, Mode.Ft8);
            Slots.Event += Session.OnSlotEvent;
            Slots.Poll();
        }

        public async Task RunUntilAsync(DateTime end)
        {
            while (Clock.UtcNow < end)
            {
                Clock.Advance(TimeSpan.FromMilliseconds(10));
                Slots.Poll();
                Tx.Poll();
                await Session.DecodeIdle;
            }
        }
    }

    [Fact]
    public async Task CallNext_InContact_ContactFinishesThenQueuedStationCalled()
    {
        var r = new Rig();
        r.Decoder.Script(Slot(0), "CQ VK3XYZ QF22", "CQ JA1AAA PM95");
        await r.RunUntilAsync(Slot(0).AddSeconds(14.8));
        r.Session.CallStation("VK3XYZ");
        await r.RunUntilAsync(Slot(1).AddSeconds(14));

        r.Session.CallNext("JA1AAA", true);
        r.Session.Snapshot.CallWhenFree.Should().Equal("JA1AAA");
        r.Session.Snapshot.Contact!.DxCall.Should().Be("VK3XYZ", "queuing leaves the contact alone");

        r.Decoder.Script(Slot(2), "W7LIT VK3XYZ -05", "CQ JA1AAA PM95");
        r.Decoder.Script(Slot(4), "W7LIT VK3XYZ RR73", "CQ JA1AAA PM95");
        r.Decoder.Script(Slot(6), "CQ JA1AAA PM95");
        await r.RunUntilAsync(Slot(7).AddSeconds(14));

        // The contact runs to its 73, then the queued station is called in my very next slot: no slot is lost.
        r.Sent.Should().Equal("VK3XYZ W7LIT DN40", "VK3XYZ W7LIT R-10", "VK3XYZ W7LIT 73", "JA1AAA W7LIT DN40");
        r.Session.Snapshot.LastLogged!.Call.Should().Be("VK3XYZ", "the first contact finished and was logged");
        r.Session.Snapshot.CallWhenFree.Should().BeEmpty("the queue entry is used up once the call starts");
    }

    [Fact]
    public async Task CallNext_InContact_NothingSentToQueuedStationWhileContactRuns()
    {
        var r = new Rig();
        r.Decoder.Script(Slot(0), "CQ VK3XYZ QF22", "CQ JA1AAA PM95");
        await r.RunUntilAsync(Slot(0).AddSeconds(14.8));
        r.Session.CallStation("VK3XYZ");
        r.Session.CallNext("JA1AAA", true);

        r.Decoder.Script(Slot(2), "W7LIT VK3XYZ -05", "CQ JA1AAA PM95");
        await r.RunUntilAsync(Slot(3).AddSeconds(14));
        r.Sent.Should().Equal("VK3XYZ W7LIT DN40", "VK3XYZ W7LIT R-10");
    }

    [Fact]
    public async Task CallNext_Cancelled_NotCalledAfterContact()
    {
        var r = new Rig();
        r.Decoder.Script(Slot(0), "CQ VK3XYZ QF22", "CQ JA1AAA PM95");
        await r.RunUntilAsync(Slot(0).AddSeconds(14.8));
        r.Session.CallStation("VK3XYZ");
        r.Session.CallNext("JA1AAA", true);
        r.Session.CallNext("JA1AAA", false);
        r.Session.Snapshot.CallWhenFree.Should().BeEmpty();

        r.Decoder.Script(Slot(2), "W7LIT VK3XYZ -05", "CQ JA1AAA PM95");
        r.Decoder.Script(Slot(4), "W7LIT VK3XYZ RR73", "CQ JA1AAA PM95");
        r.Decoder.Script(Slot(6), "CQ JA1AAA PM95");
        await r.RunUntilAsync(Slot(7).AddSeconds(14));
        r.Sent.Should().NotContain(m => m.StartsWith("JA1AAA", StringComparison.Ordinal));
    }

    [Fact]
    public async Task CallNext_NotInContact_CallsAtOnce()
    {
        var r = new Rig();
        r.Decoder.Script(Slot(0), "CQ JA1AAA PM95");
        await r.RunUntilAsync(Slot(0).AddSeconds(14.8));

        r.Session.CallNext("JA1AAA", true);
        r.Session.Snapshot.CallWhenFree.Should().BeEmpty("nothing to wait for");
        await r.RunUntilAsync(Slot(1).AddSeconds(14));
        r.Sent.Should().Equal("JA1AAA W7LIT DN40");
    }

    [Fact]
    public async Task CallNext_OffWhenNotInContact_NothingSent()
    {
        var r = new Rig();
        r.Decoder.Script(Slot(0), "CQ JA1AAA PM95");
        await r.RunUntilAsync(Slot(0).AddSeconds(14.8));

        r.Session.CallNext("JA1AAA", false);
        await r.RunUntilAsync(Slot(1).AddSeconds(14));
        r.Sent.Should().BeEmpty();
    }

    [Fact]
    public async Task CallNext_TheStationInContact_NotQueued()
    {
        var r = new Rig();
        r.Decoder.Script(Slot(0), "CQ VK3XYZ QF22");
        await r.RunUntilAsync(Slot(0).AddSeconds(14.8));
        r.Session.CallStation("VK3XYZ");

        r.Session.CallNext("VK3XYZ", true);
        r.Session.Snapshot.CallWhenFree.Should().BeEmpty();
        r.Session.Snapshot.Contact!.DxCall.Should().Be("VK3XYZ");
    }

    [Fact]
    public async Task CallNext_StationNotHeard_NotQueued()
    {
        var r = new Rig();
        r.Decoder.Script(Slot(0), "CQ VK3XYZ QF22");
        await r.RunUntilAsync(Slot(0).AddSeconds(14.8));
        r.Session.CallStation("VK3XYZ");

        r.Session.CallNext("JA1AAA", true);
        r.Session.Snapshot.CallWhenFree.Should().BeEmpty();
    }

    [Fact]
    public async Task CallNext_InContact_StationPinned()
    {
        var r = new Rig();
        r.Decoder.Script(Slot(0), "CQ VK3XYZ QF22", "CQ JA1AAA PM95");
        await r.RunUntilAsync(Slot(0).AddSeconds(14.8));
        r.Session.CallStation("VK3XYZ");

        r.Session.CallNext("JA1AAA", true);

        var s = r.Session.Snapshot;
        s.Followed.Should().Equal("JA1AAA");
        s.Rank.Following.Select(f => f.Station.Call).Should().Equal("JA1AAA");
        s.Rank.Line.Should().NotContain(x => x.Station.Call == "JA1AAA", "a pinned station is listed in Pinned only");
        s.CallWhenFree.Should().Equal("JA1AAA");
    }

    [Fact]
    public async Task CallNext_Cancelled_StaysPinnedAndNothingSent()
    {
        var r = new Rig();
        r.Decoder.Script(Slot(0), "CQ VK3XYZ QF22", "CQ JA1AAA PM95");
        await r.RunUntilAsync(Slot(0).AddSeconds(14.8));
        r.Session.CallStation("VK3XYZ");
        r.Session.CallNext("JA1AAA", true);

        r.Session.CallNext("JA1AAA", false);

        r.Session.Snapshot.Followed.Should().Equal(["JA1AAA"], "taking a station off the queue leaves the pin; the pin icon unpins");
        r.Session.Snapshot.CallWhenFree.Should().BeEmpty();
        r.Decoder.Script(Slot(2), "W7LIT VK3XYZ RR73", "CQ JA1AAA PM95");
        r.Decoder.Script(Slot(4), "CQ JA1AAA PM95");
        await r.RunUntilAsync(Slot(5).AddSeconds(14));
        r.Sent.Should().NotContain(m => m.StartsWith("JA1AAA", StringComparison.Ordinal), "pinning never transmits");
    }

    [Fact]
    public async Task CallNext_NotInContact_NotPinned()
    {
        var r = new Rig();
        r.Decoder.Script(Slot(0), "CQ JA1AAA PM95");
        await r.RunUntilAsync(Slot(0).AddSeconds(14.8));

        r.Session.CallNext("JA1AAA", true);

        r.Session.Snapshot.Followed.Should().BeEmpty("with no contact to wait for it is an ordinary call");
    }

    [Fact]
    public async Task CallNext_StationNotHeard_NotPinned()
    {
        var r = new Rig();
        r.Decoder.Script(Slot(0), "CQ VK3XYZ QF22");
        await r.RunUntilAsync(Slot(0).AddSeconds(14.8));
        r.Session.CallStation("VK3XYZ");

        r.Session.CallNext("JA1AAA", true);

        r.Session.Snapshot.Followed.Should().BeEmpty();
    }

    [Fact]
    public async Task CallNext_TheStationInContact_NotPinned()
    {
        var r = new Rig();
        r.Decoder.Script(Slot(0), "CQ VK3XYZ QF22");
        await r.RunUntilAsync(Slot(0).AddSeconds(14.8));
        r.Session.CallStation("VK3XYZ");

        r.Session.CallNext("VK3XYZ", true);

        r.Session.Snapshot.Followed.Should().BeEmpty();
    }

    [Fact]
    public async Task CallNext_PinnedFull_QueuedWithoutPinOrFault()
    {
        var r = new Rig();
        string[] others = ["K1AAA", "K2BBB", "K3CCC", "K4DDD", "K5EEE", "K6FFF", "K7GGG", "K8HHH"];
        r.Decoder.Script(Slot(0), [.. others.Select(c => $"CQ {c} FN42"), "CQ VK3XYZ QF22", "CQ JA1AAA PM95"]);
        await r.RunUntilAsync(Slot(0).AddSeconds(14.8));
        foreach (var c in others) r.Session.SetFollowed(c, true).Should().BeTrue();
        r.Session.CallStation("VK3XYZ");

        r.Session.CallNext("JA1AAA", true);

        var s = r.Session.Snapshot;
        s.CallWhenFree.Should().Equal(["JA1AAA"], "a full Pinned list does not stop the queue");
        s.Followed.Should().Equal(others);
        s.Rank.Line.Should().Contain(x => x.Station.Call == "JA1AAA", "unpinned, it stays in Next in line with its Queued button");
        s.Fault.Should().BeNull("the queue worked, so no pin-limit note");
    }

    [Fact]
    public async Task CallNext_AlreadyPinned_KeepsItsPlace()
    {
        var r = new Rig();
        r.Decoder.Script(Slot(0), "CQ VK3XYZ QF22", "CQ JA1AAA PM95", "CQ K1AAA FN42");
        await r.RunUntilAsync(Slot(0).AddSeconds(14.8));
        r.Session.SetFollowed("JA1AAA", true);
        r.Session.SetFollowed("K1AAA", true);
        r.Session.CallStation("VK3XYZ");

        r.Session.CallNext("JA1AAA", true);

        r.Session.Snapshot.Followed.Should().Equal("JA1AAA", "K1AAA");
        r.Session.Snapshot.CallWhenFree.Should().Equal("JA1AAA");
    }

    [Fact]
    public async Task CallNext_CallerWaiting_Pinned()
    {
        var r = new Rig();
        r.Decoder.Script(Slot(0), "CQ VK3XYZ QF22");
        await r.RunUntilAsync(Slot(0).AddSeconds(14.8));
        r.Session.CallStation("VK3XYZ");
        r.Decoder.Script(Slot(2), "W7LIT VK3XYZ -05", "W7LIT JA1AAA PM95");
        await r.RunUntilAsync(Slot(2).AddSeconds(14.8));

        r.Session.CallNext("JA1AAA", true);

        r.Session.Snapshot.Followed.Should().Equal("JA1AAA");
        r.Session.Snapshot.Waiting.Single(w => w.Call == "JA1AAA").AnswerAfter.Should().BeTrue();
    }

    [Fact]
    public async Task CallNext_QueuedPinnedStationWorked_UnpinnedOnceLogged()
    {
        var r = new Rig();
        r.Decoder.Script(Slot(0), "CQ VK3XYZ QF22", "CQ JA1AAA PM95");
        await r.RunUntilAsync(Slot(0).AddSeconds(14.8));
        r.Session.CallStation("VK3XYZ");
        r.Session.CallNext("JA1AAA", true);

        r.Decoder.Script(Slot(2), "W7LIT VK3XYZ -05", "CQ JA1AAA PM95");
        r.Decoder.Script(Slot(4), "W7LIT VK3XYZ RR73", "CQ JA1AAA PM95");
        r.Decoder.Script(Slot(6), "CQ JA1AAA PM95");
        r.Decoder.Script(Slot(8), "W7LIT JA1AAA -08");
        r.Decoder.Script(Slot(10), "W7LIT JA1AAA RR73");
        await r.RunUntilAsync(Slot(11).AddSeconds(14));

        r.Sent.Should().Contain("JA1AAA W7LIT DN40");
        r.Session.Snapshot.LastLogged!.Call.Should().Be("JA1AAA");
        r.Session.Snapshot.Followed.Should().BeEmpty("a pinned station is unpinned once a contact with it is logged");
    }

    [Fact]
    public async Task CallNext_CallerWaiting_AnsweredAfterContactAndCanBeCancelled()
    {
        var r = new Rig();
        r.Decoder.Script(Slot(0), "CQ VK3XYZ QF22");
        await r.RunUntilAsync(Slot(0).AddSeconds(14.8));
        r.Session.CallStation("VK3XYZ");
        r.Decoder.Script(Slot(2), "W7LIT VK3XYZ -05", "W7LIT JA1AAA PM95");
        await r.RunUntilAsync(Slot(2).AddSeconds(14.8));
        r.Session.Snapshot.Waiting.Should().ContainSingle(w => w.Call == "JA1AAA");

        r.Session.CallNext("JA1AAA", true);
        r.Session.Snapshot.Waiting.Single(w => w.Call == "JA1AAA").AnswerAfter.Should().BeTrue();
        r.Session.Snapshot.CallWhenFree.Should().BeEmpty("a caller is answered by the engine, not called again from the list");
        r.Session.Snapshot.Contact!.DxCall.Should().Be("VK3XYZ");

        r.Session.CallNext("JA1AAA", false);
        r.Session.Snapshot.Waiting.Single(w => w.Call == "JA1AAA").AnswerAfter.Should().BeFalse();
    }

    [Fact]
    public async Task CallNext_CallerWaiting_AnsweredWhenContactEnds()
    {
        var r = new Rig();
        r.Decoder.Script(Slot(0), "CQ VK3XYZ QF22");
        await r.RunUntilAsync(Slot(0).AddSeconds(14.8));
        r.Session.CallStation("VK3XYZ");
        r.Decoder.Script(Slot(2), "W7LIT VK3XYZ -05", "W7LIT JA1AAA PM95");
        await r.RunUntilAsync(Slot(2).AddSeconds(14.8));
        r.Session.CallNext("JA1AAA", true);

        r.Decoder.Script(Slot(4), "W7LIT VK3XYZ RR73", "W7LIT JA1AAA PM95");
        r.Decoder.Script(Slot(6), "W7LIT JA1AAA PM95");
        await r.RunUntilAsync(Slot(7).AddSeconds(14));
        r.Sent.Should().Contain(m => m.StartsWith("JA1AAA W7LIT", StringComparison.Ordinal));
        r.Session.Snapshot.LastLogged!.Call.Should().Be("VK3XYZ");
    }

    [Fact]
    public async Task ApplyDecodes_MarkedStationNowInContact_MarkDropped()
    {
        // A station both marked and answered after this contact is worked once, not called again when that contact ends.
        var r = new Rig();
        r.Decoder.Script(Slot(0), "CQ VK3XYZ QF22");
        await r.RunUntilAsync(Slot(0).AddSeconds(14.8));
        r.Session.CallStation("VK3XYZ");
        r.Decoder.Script(Slot(2), "W7LIT VK3XYZ -05", "W7LIT JA1AAA PM95");
        await r.RunUntilAsync(Slot(2).AddSeconds(14.8));
        r.Session.SetCallWhenFree("JA1AAA", true);
        r.Session.AnswerAfterThisContact("JA1AAA");
        r.Session.Snapshot.CallWhenFree.Should().Equal("JA1AAA");

        r.Decoder.Script(Slot(4), "W7LIT VK3XYZ RR73", "W7LIT JA1AAA PM95");
        r.Decoder.Script(Slot(6), "W7LIT JA1AAA PM95");
        r.Decoder.Script(Slot(8), "W7LIT JA1AAA R-10");
        await r.RunUntilAsync(Slot(8).AddSeconds(14.8));
        r.Session.Snapshot.Contact!.DxCall.Should().Be("JA1AAA");
        r.Session.Snapshot.CallWhenFree.Should().BeEmpty();
    }

    [Fact]
    public async Task HaltAsync_Queued_QueueClearedAndNothingSent()
    {
        var r = new Rig();
        r.Decoder.Script(Slot(0), "CQ VK3XYZ QF22", "CQ JA1AAA PM95");
        await r.RunUntilAsync(Slot(0).AddSeconds(14.8));
        r.Session.CallStation("VK3XYZ");
        r.Session.CallNext("JA1AAA", true);
        await r.Session.HaltAsync();
        r.Session.Snapshot.CallWhenFree.Should().BeEmpty();

        r.Decoder.Script(Slot(2), "CQ JA1AAA PM95");
        await r.RunUntilAsync(Slot(3).AddSeconds(14));
        r.Sent.Should().NotContain(m => m.StartsWith("JA1AAA", StringComparison.Ordinal));
    }

    private sealed class ScriptDecoder : IDecoder
    {
        private readonly Dictionary<DateTime, string[]> _script = [];

        public void Script(DateTime slot, params string[] lines)
        {
            lock (_script) _script[slot] = lines;
        }

        public Task<DecodeResult> DecodeAsync(SlotAudio slot, DecodeContext ctx, CancellationToken ct)
        {
            string[] lines;
            lock (_script) lines = _script.GetValueOrDefault(slot.SlotStartUtc) ?? [];
            var decodes = lines.Select((l, i) => new Decode(slot.SlotStartUtc, -10, 0.1, 800 + 300 * i, l, false)).ToList();
            return Task.FromResult(new DecodeResult(decodes, TimeSpan.FromSeconds(0.1), DecodeStatus.Ok));
        }
    }

    private sealed class SilentSource : ISlotSource
    {
        public void BeginSlot(DateTime slotStartUtc, Mode mode)
        {
        }

        public void CancelSlot()
        {
        }

        public SlotAudio? Cutoff(DateTime slotStartUtc, Mode mode) => new(slotStartUtc, mode, new short[16]);
    }
}
