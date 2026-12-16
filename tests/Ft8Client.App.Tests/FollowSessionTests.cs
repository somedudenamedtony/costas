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
using Ft8Client.Core.Blocking;
using Ft8Client.Core.Decoding;
using Ft8Client.Core.Ranking;
using Ft8Client.Core.Time;
using Ft8Client.Data.Reference;
using Ft8Client.Rig;

namespace Ft8Client.App.Tests;

/// <summary>Pinning a station (issue #259): at the top of the list, kept while quiet, unpinned once worked, and never transmits.</summary>
public class FollowSessionTests
{
    // Even slots are the DX stations'; I send in the odd ones.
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

        public Rig(BlockList? blocked = null)
        {
            var freqs = ReferenceData.LoadFrequencies();
            Tx = new Transmitter(new SimulatedRig(Clock), new NullAudioOutput { Now = () => Clock.UtcNow }, Clock, freqs);
            var config = new SessionConfig { MyCall = "W7LIT", MyGrid = "DN40", FixedTxOffsetHz = 1500, Blocked = blocked ?? BlockList.Empty };
            Session = new Session(config, Decoder, new SilentSource(), Tx, Clock, ReferenceData.LoadCountries(), freqs);
            Session.Transmitting += (tx, _) => Sent.Add(tx.Plan.Message);
            Slots = new SlotClock(Clock, Mode.Ft8);
            Slots.Event += Session.OnSlotEvent;
            Slots.Poll();
        }

        // With activeOperator, a click every minute keeps the Tx watchdog from expiring.
        public async Task RunUntilAsync(DateTime end, bool activeOperator = false)
        {
            var lastClick = Clock.UtcNow;
            while (Clock.UtcNow < end)
            {
                Clock.Advance(TimeSpan.FromMilliseconds(10));
                if (activeOperator && Clock.UtcNow - lastClick >= TimeSpan.FromMinutes(1))
                {
                    Session.Activity();
                    lastClick = Clock.UtcNow;
                }
                Slots.Poll();
                Tx.Poll();
                await Session.DecodeIdle;
            }
        }

        public IEnumerable<string> Following => Session.Snapshot.Rank.Following.Select(x => x.Station.Call);
    }

    [Fact]
    public async Task SetFollowed_BusyStation_PinnedInFollowingAndNotInWatching()
    {
        var r = new Rig();
        r.Decoder.Script(Slot(0), "K1ABC ZL2RPA -10", "CQ JA1XYZ PM95");
        await r.RunUntilAsync(Slot(0).AddSeconds(14.8));

        r.Session.SetFollowed("zl2rpa", true).Should().BeTrue();

        r.Session.Snapshot.Followed.Should().Equal("ZL2RPA");
        r.Following.Should().Equal("ZL2RPA");
        r.Session.Snapshot.Rank.Watching.Should().NotContain(x => x.Station.Call == "ZL2RPA");
        r.Session.Snapshot.Rank.Line.Select(x => x.Station.Call).Should().Equal("JA1XYZ");
    }

    [Fact]
    public async Task SetFollowed_StationNotHeard_Refused()
    {
        var r = new Rig();
        r.Decoder.Script(Slot(0), "CQ JA1XYZ PM95");
        await r.RunUntilAsync(Slot(0).AddSeconds(14.8));

        r.Session.SetFollowed("ZL2RPA", true).Should().BeFalse();
        r.Session.Snapshot.Followed.Should().BeEmpty();
    }

    [Fact]
    public async Task SetFollowed_Off_StationBackInItsList()
    {
        var r = new Rig();
        r.Decoder.Script(Slot(0), "CQ ZL2RPA RF70");
        await r.RunUntilAsync(Slot(0).AddSeconds(14.8));
        r.Session.SetFollowed("ZL2RPA", true);

        r.Session.SetFollowed("ZL2RPA", false).Should().BeTrue();
        r.Session.SetFollowed("ZL2RPA", false).Should().BeFalse("it is no longer followed");

        r.Following.Should().BeEmpty();
        r.Session.Snapshot.Rank.Line.Select(x => x.Station.Call).Should().Equal("ZL2RPA");
    }

    [Fact]
    public async Task ApplyDecodes_FollowedStationAnswersOthersAndSignsOff_NothingSent()
    {
        var r = new Rig();
        r.Decoder.Script(Slot(0), "CQ ZL2RPA RF70");
        r.Decoder.Script(Slot(2), "K1ABC ZL2RPA -10");
        r.Decoder.Script(Slot(4), "K1ABC ZL2RPA RR73");
        r.Decoder.Script(Slot(6), "CQ ZL2RPA RF70");
        await r.RunUntilAsync(Slot(0).AddSeconds(14.8));
        r.Session.SetFollowed("ZL2RPA", true);

        await r.RunUntilAsync(Slot(7).AddSeconds(14), activeOperator: true);

        r.Sent.Should().BeEmpty("following never transmits");
        r.Following.Should().Equal("ZL2RPA");
        r.Session.Snapshot.Rank.Following[0].Callable.Should().BeTrue("it is calling CQ again");
    }

    [Fact]
    public async Task ApplyDecodes_FollowedStationQuietTenMinutes_StillListedAndMarkedQuiet()
    {
        var r = new Rig();
        r.Decoder.Script(Slot(0), "CQ ZL2RPA RF70", "CQ JA1XYZ PM95");
        await r.RunUntilAsync(Slot(0).AddSeconds(14.8));
        r.Session.SetFollowed("ZL2RPA", true);
        r.Session.Snapshot.FollowedQuiet.Should().BeEmpty();

        await r.RunUntilAsync(Slot(40).AddSeconds(14.8));

        r.Following.Should().Equal("ZL2RPA");
        var f = r.Session.Snapshot.Rank.Following[0];
        f.Callable.Should().BeFalse();
        f.Reason!.Kind.Should().Be(WatchReasonKind.WentQuiet);
        r.Session.Snapshot.FollowedQuiet.Should().Equal("ZL2RPA");
        r.Session.Snapshot.Stations.Should().NotContain(x => x.Call == "JA1XYZ", "a station not followed leaves after 5 minutes");
        r.Sent.Should().BeEmpty();
    }

    [Fact]
    public async Task SetFollowed_TooMany_RefusedWithANoteThatGoesOnTheNextFollow()
    {
        var r = new Rig();
        var calls = Enumerable.Range(0, FollowList.Max + 1).Select(i => $"K{i}ABC").ToList();
        r.Decoder.Script(Slot(0), calls.Select(c => $"CQ {c} FN42").ToArray());
        await r.RunUntilAsync(Slot(0).AddSeconds(14.8));
        foreach (var c in calls.Take(FollowList.Max)) r.Session.SetFollowed(c, true).Should().BeTrue();

        r.Session.SetFollowed(calls[^1], true).Should().BeFalse();

        r.Session.Snapshot.Followed.Should().Equal(calls.Take(FollowList.Max));
        r.Session.Snapshot.Fault.Should().Be($"You have pinned {FollowList.Max} stations already. Unpin one to pin {calls[^1]}.");

        r.Session.SetFollowed(calls[0], false);
        r.Session.Snapshot.Fault.Should().BeNull();
        r.Session.SetFollowed(calls[^1], true).Should().BeTrue();
        r.Session.Snapshot.Followed[^1].Should().Be(calls[^1]);
    }

    [Fact]
    public async Task Record_ContactWithPinnedStationLogged_UnpinnedOthersStay()
    {
        var r = new Rig();
        r.Decoder.Script(Slot(0), "CQ VK3XYZ QF22", "CQ JA1XYZ PM95");
        await r.RunUntilAsync(Slot(0).AddSeconds(14.8));
        r.Session.SetFollowed("VK3XYZ", true);
        r.Session.SetFollowed("JA1XYZ", true);
        r.Session.CallStation("VK3XYZ");

        r.Decoder.Script(Slot(2), "W7LIT VK3XYZ -05", "CQ JA1XYZ PM95");
        r.Decoder.Script(Slot(4), "W7LIT VK3XYZ RR73", "CQ JA1XYZ PM95");
        await r.RunUntilAsync(Slot(2).AddSeconds(14.8));
        r.Session.Snapshot.Followed.Should().Equal(["VK3XYZ", "JA1XYZ"], "it stays pinned while the contact runs");

        await r.RunUntilAsync(Slot(5).AddSeconds(14));
        r.Sent.Should().Equal("VK3XYZ W7LIT DN40", "VK3XYZ W7LIT R-10", "VK3XYZ W7LIT 73");
        await WaitForAsync(() => r.Session.Snapshot.LastLogged?.Call == "VK3XYZ");
        r.Session.Snapshot.Followed.Should().Equal("JA1XYZ");
        r.Following.Should().Equal("JA1XYZ");
    }

    [Fact]
    public async Task ApplyDecodes_PinnedStationContactNotLogged_StaysPinned()
    {
        var r = new Rig();
        r.Decoder.Script(Slot(0), "CQ VK3XYZ QF22");
        await r.RunUntilAsync(Slot(0).AddSeconds(14.8));
        r.Session.SetFollowed("VK3XYZ", true);
        r.Session.CallStation("VK3XYZ");

        // It picks someone else instead: the contact ends unlogged and the pin stays.
        r.Decoder.Script(Slot(2), "K1ABC VK3XYZ -05");
        await r.RunUntilAsync(Slot(3).AddSeconds(14));

        r.Session.Snapshot.LastLogged.Should().BeNull();
        r.Session.Snapshot.Followed.Should().Equal("VK3XYZ");
    }

    // Waits for a condition the deferred log write sets, with a generous deadline (no fixed sleeps).
    private static async Task WaitForAsync(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(20);
        while (!condition())
        {
            if (DateTime.UtcNow > deadline) throw new TimeoutException("Condition not met within 20 s");
            await Task.Delay(10);
        }
    }

    [Fact]
    public async Task SetBand_Followed_FollowingCleared()
    {
        var r = new Rig();
        r.Decoder.Script(Slot(0), "CQ ZL2RPA RF70");
        await r.RunUntilAsync(Slot(0).AddSeconds(14.8));
        r.Session.SetFollowed("ZL2RPA", true);

        r.Session.SetBand("40m", Mode.Ft8);

        r.Session.Snapshot.Followed.Should().BeEmpty();
        r.Following.Should().BeEmpty();
    }

    [Fact]
    public async Task Reconfigure_FollowedCallBlocked_Unfollowed()
    {
        var r = new Rig();
        r.Decoder.Script(Slot(0), "CQ ZL2RPA RF70", "CQ JA1XYZ PM95");
        await r.RunUntilAsync(Slot(0).AddSeconds(14.8));
        r.Session.SetFollowed("ZL2RPA", true);
        r.Session.SetFollowed("JA1XYZ", true);

        r.Session.Reconfigure(new SessionConfig
        {
            MyCall = "W7LIT", MyGrid = "DN40", FixedTxOffsetHz = 1500, Blocked = new BlockList([new BlockedCall("ZL2RPA", null, null)]),
        });

        r.Session.Snapshot.Followed.Should().Equal("JA1XYZ");
        r.Following.Should().Equal("JA1XYZ");
    }

    [Fact]
    public async Task SetCallWhenFree_FollowedStationSignsOff_CalledInMyNextSlot()
    {
        var r = new Rig();
        r.Decoder.Script(Slot(0), "K1ABC ZL2RPA -10");
        await r.RunUntilAsync(Slot(0).AddSeconds(14.8));
        r.Session.SetFollowed("ZL2RPA", true);
        r.Session.SetCallWhenFree("ZL2RPA", true);

        r.Decoder.Script(Slot(2), "K1ABC ZL2RPA RR73");
        await r.RunUntilAsync(Slot(3).AddSeconds(14));

        r.Sent.Should().Equal("ZL2RPA W7LIT DN40");
        r.Following.Should().ContainSingle("it stays followed through the contact").Which.Should().Be("ZL2RPA");
    }

    [Fact]
    public async Task ApplyDecodes_MarkedFollowedStationQuietPastFiveMinutes_MarkLapsesAsWithoutFollowing()
    {
        var r = new Rig();
        r.Decoder.Script(Slot(0), "K1ABC ZL2RPA -10");
        await r.RunUntilAsync(Slot(0).AddSeconds(14.8));
        r.Session.SetFollowed("ZL2RPA", true);
        r.Session.SetCallWhenFree("ZL2RPA", true);

        // Silent for 5 minutes, then calling CQ again: the mark would have gone with the station, so it goes here too.
        r.Decoder.Script(Slot(22), "CQ ZL2RPA RF70");
        await r.RunUntilAsync(Slot(21).AddSeconds(14), activeOperator: true);
        r.Session.Snapshot.CallWhenFree.Should().BeEmpty();
        r.Session.Snapshot.FollowedQuiet.Should().Equal("ZL2RPA");

        await r.RunUntilAsync(Slot(23).AddSeconds(14), activeOperator: true);
        r.Sent.Should().BeEmpty();
        r.Following.Should().Equal("ZL2RPA");
        r.Session.Snapshot.FollowedQuiet.Should().BeEmpty("it was heard again");
    }

    [Fact]
    public async Task SetCallWhenFree_FollowedStationQuietPastFiveMinutes_MarkNotKept()
    {
        var r = new Rig();
        r.Decoder.Script(Slot(0), "K1ABC ZL2RPA -10");
        await r.RunUntilAsync(Slot(0).AddSeconds(14.8));
        r.Session.SetFollowed("ZL2RPA", true);
        await r.RunUntilAsync(Slot(22).AddSeconds(14.8), activeOperator: true);

        r.Session.SetCallWhenFree("ZL2RPA", true);

        r.Session.Snapshot.CallWhenFree.Should().BeEmpty();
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
            var decodes = lines.Select((l, i) => new Decode(slot.SlotStartUtc, -10, 0.1, 400 + 250 * i, l, false)).ToList();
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
