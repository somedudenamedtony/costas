// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.

using System.Reflection;
using Ft8Client.App.Engine;
using Ft8Client.App.ViewModels;
using Ft8Client.Core;
using Ft8Client.Core.Logbook;
using Ft8Client.Core.Ranking;
using Ft8Client.Core.Stations;

namespace Ft8Client.App.Tests;

/// <summary>
/// Pinning and unpinning (issue #259) move the station between Pinned and the call lists at once, not at the next decode:
/// a pinned station is in no other list (docs/02-ui-spec.md, "Pinned").
/// </summary>
public class OperatePinMoveTests
{
    private static readonly DateTime Slot = new(2026, 11, 1, 18, 30, 0, DateTimeKind.Utc);

    public class Recorder : DispatchProxy
    {
        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) => null;
    }

    private static RankedStation Cq(string call, NeedTag need = NeedTag.NewCountry, int snr = -10) =>
        new(new Station { Call = call, LastHeardUtc = Slot.AddSeconds(-3), State = StationState.CallingCq, LastSnr = snr, CqStreak = 1 },
            new NeedResult(need, need == NeedTag.Worked ? 5 : 1), new HearsYou(HearsYouKind.None), Chance.Good, true, null);

    // A snapshot of the same slot (no new decode), as the session publishes it right after a pin or unpin.
    private static SessionSnapshot Snap(IReadOnlyList<RankedStation> line, IReadOnlyList<RankedStation> following,
                                        IReadOnlyList<RankedStation>? worked = null) => new()
    {
        Mode = Mode.Ft8,
        Band = "20m",
        LastDecodedSlot = Slot,
        Rank = new RankResult(line, [], worked ?? [], []) { Following = following },
        Followed = following.Select(f => f.Station.Call).ToList(),
    };

    private static OperateViewModel Vm() =>
        new(DispatchProxy.Create<IOperateCommands, Recorder>(), () => Slot.AddSeconds(8));

    [Fact]
    public void Apply_StationPinnedMidSlot_LeavesNextInLineAtOnce()
    {
        var vm = Vm();
        vm.Apply(Snap([Cq("F5RXL"), Cq("EA2BFM"), Cq("DL8YHR")], []), [], 0);

        vm.Apply(Snap([Cq("F5RXL"), Cq("DL8YHR")], [Cq("EA2BFM")]), [], 0);

        vm.Line.Select(r => r.Call).Should().Equal("F5RXL", "DL8YHR");
        vm.Following.Select(r => r.Call).Should().Equal("EA2BFM");
    }

    [Fact]
    public void Apply_StationPinnedWithPointerOverTheList_StillLeavesAtOnce()
    {
        var vm = Vm();
        vm.Apply(Snap([Cq("F5RXL"), Cq("EA2BFM")], []), [], 0);
        vm.PointerEnteredLine();

        vm.Apply(Snap([Cq("F5RXL")], [Cq("EA2BFM")]), [], 0);

        vm.Line.Select(r => r.Call).Should().Equal("F5RXL");
        vm.ListUpdated.Should().BeFalse();
    }

    [Fact]
    public void Apply_StationPinnedFromRepeats_LeavesRepeatsAtOnce()
    {
        var vm = Vm();
        vm.Apply(Snap([Cq("F5RXL")], [], worked: [Cq("K9XYZ", NeedTag.Worked), Cq("G4AAA", NeedTag.Worked)]), [], 0);

        vm.Apply(Snap([Cq("F5RXL")], [Cq("G4AAA", NeedTag.Worked)], worked: [Cq("K9XYZ", NeedTag.Worked)]), [], 0);

        vm.Repeats.Select(r => r.Call).Should().Equal("K9XYZ");
        vm.Line.Select(r => r.Call).Should().Equal("F5RXL");
    }

    [Fact]
    public void Apply_StationUnpinnedMidSlot_ReturnsAtItsRankAndShownRowsKeepTheirOrder()
    {
        var vm = Vm();
        vm.Apply(Snap([Cq("F5RXL"), Cq("DL8YHR")], [Cq("EA2BFM")]), [], 0);

        // The fresh rank would also swap the two shown rows; only the returning station is new.
        vm.Apply(Snap([Cq("DL8YHR"), Cq("EA2BFM"), Cq("F5RXL")], []), [], 0);

        vm.Line.Select(r => r.Call).Should().Equal("F5RXL", "EA2BFM", "DL8YHR");
        vm.HasFollowing.Should().BeFalse();
    }

    [Fact]
    public void Apply_StationUnpinnedWithPointerOverTheList_WaitsAsAnUpdatedList()
    {
        var vm = Vm();
        vm.Apply(Snap([Cq("F5RXL")], [Cq("EA2BFM")]), [], 0);
        vm.PointerEnteredLine();

        vm.Apply(Snap([Cq("F5RXL"), Cq("EA2BFM")], []), [], 0);

        vm.Line.Select(r => r.Call).Should().Equal("F5RXL");
        vm.ListUpdated.Should().BeTrue();

        vm.PointerExitedLine();
        vm.Line.Select(r => r.Call).Should().Equal("F5RXL", "EA2BFM");
    }

    [Fact]
    public void Apply_SameSlotWithNoPinChange_ListNotReordered()
    {
        var vm = Vm();
        vm.Apply(Snap([Cq("F5RXL"), Cq("DL8YHR")], [Cq("EA2BFM")]), [], 0);

        vm.Apply(Snap([Cq("DL8YHR"), Cq("F5RXL")], [Cq("EA2BFM")]), [], 0);

        vm.Line.Select(r => r.Call).Should().Equal("F5RXL", "DL8YHR");
    }

    [Fact]
    public void Apply_PinChangeAndANewSlotTogether_PinnedStationGoesAndTheNewListStaysHeld()
    {
        var vm = Vm();
        vm.Apply(Snap([Cq("F5RXL"), Cq("EA2BFM")], []), [], 0);
        vm.PointerEnteredLine();

        var next = Snap([Cq("JA1XYZ"), Cq("F5RXL")], [Cq("EA2BFM")]) with { LastDecodedSlot = Slot.AddSeconds(15) };
        vm.Apply(next, [], 0);

        vm.Line.Select(r => r.Call).Should().Equal("F5RXL");
        vm.ListUpdated.Should().BeTrue();

        vm.PointerExitedLine();
        vm.Line.Select(r => r.Call).Should().Equal("JA1XYZ", "F5RXL");
    }

    [Fact]
    public void Edit_HeldList_ChangesShownAndWaitingLists()
    {
        var now = Slot;
        var stabilizer = new LineStabilizer<List<string>>(() => now);
        stabilizer.Offer(["A", "B"]);
        stabilizer.PointerEntered();
        stabilizer.Offer(["C", "B"]);
        List<string>? seen = null;
        stabilizer.AppliedChanged += l => seen = l;

        stabilizer.Edit(l => [.. l.Where(x => x != "B")]);

        stabilizer.Applied.Should().Equal("A");
        stabilizer.Pending.Should().Equal("C");
        seen.Should().Equal("A");
    }

    [Fact]
    public void Edit_NothingShownYet_DoesNothing()
    {
        var stabilizer = new LineStabilizer<List<string>>(() => Slot);
        var raised = false;
        stabilizer.AppliedChanged += _ => raised = true;

        stabilizer.Edit(l => l);

        stabilizer.Applied.Should().BeNull();
        stabilizer.Pending.Should().BeNull();
        raised.Should().BeFalse();
    }
}
