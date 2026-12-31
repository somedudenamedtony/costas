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
using Ft8Client.Core.Contacts;
using Ft8Client.Core.Logbook;
using Ft8Client.Core.Ranking;
using Ft8Client.Core.Stations;

namespace Ft8Client.App.Tests;

public class LineHighlightTests
{
    private static readonly DateTime Slot = new(2026, 10, 12, 14, 30, 0, DateTimeKind.Utc);

    private static RankedStation Ranked(string call, NeedTag need) =>
        new(new Station { Call = call, LastHeardUtc = Slot.AddSeconds(-15), State = StationState.CallingCq, LastSnr = -19 },
            new NeedResult(need, 1), new HearsYou(HearsYouKind.None), Chance.Good, true, null);

    private static ContactView Calling(string call, ContactOutcome outcome = ContactOutcome.InProgress) =>
        new(call, "EN63", ContactFlow.AnswerCq, outcome, null, null,
            [new ContactStep(true, $"{call} W7LIT DN40", StepState.Now, 0, null)], false, false, string.Empty);

    private static OperateViewModel Build(SessionSnapshot s)
    {
        var operate = new OperateViewModel(DispatchProxy.Create<IOperateCommands, MiniViewModelTests.Recorder>(), () => Slot.AddSeconds(6));
        operate.Apply(s, [], 0);
        return operate;
    }

    [Fact]
    public void Apply_InContact_LeavesThatStationOutOfLineAndRepeats()
    {
        var s = new SessionSnapshot
        {
            Mode = Mode.Ft8,
            Contact = Calling("W9TJP"),
            Rank = new RankResult([Ranked("W9TJP", NeedTag.NewCall), Ranked("WD8DFW", NeedTag.NewCall)], [],
                [Ranked("W9TJP", NeedTag.Worked), Ranked("K5UZI", NeedTag.Worked)], []),
        };

        var operate = Build(s);

        operate.Line.Select(r => r.Call).Should().Equal("WD8DFW");
        operate.Line[0].Rank.Should().Be(1, "the rows are numbered without the station in contact");
        operate.Repeats.Select(r => r.Call).Should().Equal("K5UZI");
        operate.Repeats[0].Rank.Should().Be(1);
    }

    [Fact]
    public void Apply_InContactDifferentCase_StillLeftOut()
    {
        var s = new SessionSnapshot
        {
            Mode = Mode.Ft8,
            Contact = Calling("w9tjp"),
            Rank = new RankResult([Ranked("W9TJP", NeedTag.NewCall), Ranked("WD8DFW", NeedTag.NewCall)], [], [], []),
        };

        Build(s).Line.Select(r => r.Call).Should().Equal("WD8DFW");
    }

    [Theory]
    [InlineData(ContactOutcome.Abandoned)]
    [InlineData(ContactOutcome.NoReply)]
    public void Apply_ContactOverUnlogged_StationListed(ContactOutcome outcome)
    {
        var s = new SessionSnapshot
        {
            Mode = Mode.Ft8,
            Contact = Calling("W9TJP", outcome),
            Rank = new RankResult([Ranked("W9TJP", NeedTag.NewCall)], [], [Ranked("K5UZI", NeedTag.Worked)], []),
        };

        var operate = Build(s);

        operate.Line.Select(r => r.Call).Should().Equal("W9TJP");
        operate.Repeats.Select(r => r.Call).Should().Equal("K5UZI");
    }

    private static RankedStation CallingMe(string call, int secondsAgo = 15) =>
        new(new Station { Call = call, LastHeardUtc = Slot.AddSeconds(-secondsAgo), State = StationState.CallingMe, LastSnr = -10 },
            new NeedResult(NeedTag.NewCall, 1), new HearsYou(HearsYouKind.None), Chance.Good, true, null);

    private static LoggedContact Logged(string call, DateTime utc, Mode mode = Mode.Ft8, string band = "20m", long id = 1) =>
        new(id, call, NeedTag.NewCall, string.Empty, band, mode, -10, -12, utc);

    [Fact]
    public void Apply_ContactLoggedWhileListHeld_StationStaysOut()
    {
        // Owner report 2026-12-31: the list ranked before the log, held under the pointer, put the station just worked
        // back at the top as a new call calling me, with an Answer button.
        var rank = new RankResult([CallingMe("W9TJP"), Ranked("WD8DFW", NeedTag.NewCall)], [], [], []);
        var idle = new SessionSnapshot { Mode = Mode.Ft8, Band = "20m", Rank = rank };
        var operate = Build(idle);
        operate.PointerEnteredLine();

        operate.Apply(idle with { Contact = Calling("W9TJP") }, [], 0);
        operate.Line.Select(r => r.Call).Should().Equal("WD8DFW");

        operate.Apply(idle with { Contact = Calling("W9TJP", ContactOutcome.Logged) }, [], 0);
        operate.Line.Select(r => r.Call).Should().Equal(["WD8DFW"], "the log entry has not arrived yet");

        operate.Apply(idle with { Contact = Calling("W9TJP", ContactOutcome.Logged), LastLogged = Logged("W9TJP", Slot.AddSeconds(5)) }, [], 0);
        operate.Line.Select(r => r.Call).Should().Equal("WD8DFW");

        operate.Apply(idle with { LastLogged = Logged("W9TJP", Slot.AddSeconds(5)) }, [], 0);
        operate.Line.Select(r => r.Call).Should().Equal(["WD8DFW"], "the contact card has gone idle, but the list is still the one ranked before the log");
    }

    [Fact]
    public void Apply_LoggedBeforeNextDecode_StationStaysOut()
    {
        // Not held: the snapshot's ranking is still the one from before the log until the next slot decodes.
        var rank = new RankResult([CallingMe("W9TJP"), Ranked("WD8DFW", NeedTag.NewCall)], [], [], []);
        var s = new SessionSnapshot { Mode = Mode.Ft8, Band = "20m", Rank = rank, LastLogged = Logged("W9TJP", Slot.AddSeconds(5)) };

        Build(s).Line.Select(r => r.Call).Should().Equal("WD8DFW");
    }

    [Fact]
    public void Apply_LoggedThenHeardAgain_Listed()
    {
        var rank = new RankResult([CallingMe("W9TJP", secondsAgo: 15)], [], [], []);
        var s = new SessionSnapshot { Mode = Mode.Ft8, Band = "20m", Rank = rank, LastLogged = Logged("W9TJP", Slot.AddSeconds(-40)) };

        Build(s).Line.Select(r => r.Call).Should().Equal(["W9TJP"], "a row heard after the log is ranked with the log in it");
    }

    [Theory]
    [InlineData(Mode.Ft4, "20m")]
    [InlineData(Mode.Ft8, "40m")]
    public void Apply_LoggedOnAnotherBandOrMode_Listed(Mode mode, string band)
    {
        var rank = new RankResult([CallingMe("W9TJP")], [], [], []);
        var s = new SessionSnapshot { Mode = Mode.Ft8, Band = "20m", Rank = rank, LastLogged = Logged("W9TJP", Slot.AddSeconds(5), mode, band) };

        Build(s).Line.Select(r => r.Call).Should().Equal("W9TJP");
    }

    [Fact]
    public void Apply_LoggedStationInStaleRepeats_StaysOut()
    {
        var rank = new RankResult([], [], [Ranked("W9TJP", NeedTag.Worked), Ranked("K5UZI", NeedTag.Worked)], []);
        var s = new SessionSnapshot { Mode = Mode.Ft8, Band = "20m", Rank = rank, LastLogged = Logged("W9TJP", Slot.AddSeconds(5)) };

        Build(s).Repeats.Select(r => r.Call).Should().Equal("K5UZI");
    }

    [Fact]
    public void Apply_FreshListAfterLog_ShowsOthersAtOnce()
    {
        var before = new RankResult([CallingMe("W9TJP"), Ranked("WD8DFW", NeedTag.NewCall)], [], [], []);
        var idle = new SessionSnapshot { Mode = Mode.Ft8, Band = "20m", Rank = before, LastDecodedSlot = Slot.AddSeconds(-15) };
        var operate = Build(idle);

        var after = new RankResult([Ranked("WD8DFW", NeedTag.NewCall), Ranked("N0CALL", NeedTag.NewCall)], [], [Ranked("W9TJP", NeedTag.Worked)], []);
        operate.Apply(idle with { Rank = after, LastDecodedSlot = Slot, LastLogged = Logged("W9TJP", Slot.AddSeconds(-5)) }, [], 0);

        operate.Line.Select(r => r.Call).Should().Equal("WD8DFW", "N0CALL");
    }

    [Fact]
    public void Apply_OnlyStationIsInContact_LineEmpty()
    {
        var s = new SessionSnapshot { Mode = Mode.Ft8, Contact = Calling("W9TJP"), Rank = new RankResult([Ranked("W9TJP", NeedTag.NewCall)], [], [], []) };

        var operate = Build(s);

        operate.Line.Should().BeEmpty();
        operate.LineEmpty.Should().BeTrue();
    }

    [Fact]
    public void Apply_InContactPastRowLimit_MoreCountsWithoutIt()
    {
        var line = Enumerable.Range(0, OperateViewModel.MaxLine + 2).Select(i => Ranked($"K{i}AA", NeedTag.NewCall)).ToList();
        var s = new SessionSnapshot { Mode = Mode.Ft8, Contact = Calling("K0AA"), Rank = new RankResult(line, [], [], []) };

        var operate = Build(s);

        operate.Line.Should().HaveCount(OperateViewModel.MaxLine);
        operate.Line.Should().NotContain(r => r.Call == "K0AA");
        operate.MoreText.Should().Be("and 1 more");
    }

    [Fact]
    public void Apply_ContactStartsAndEndsWithPointerOverList_RowLeavesAndComesBackAtOnce()
    {
        var rank = new RankResult([Ranked("W9TJP", NeedTag.NewCall), Ranked("WD8DFW", NeedTag.NewCall)], [], [Ranked("K5UZI", NeedTag.Worked)], []);
        var idle = new SessionSnapshot { Mode = Mode.Ft8, Rank = rank };
        var operate = Build(idle);
        operate.PointerEnteredLine();
        operate.PointerEnteredRepeats();

        operate.Apply(idle with { Contact = Calling("W9TJP") }, [], 0);
        operate.Line.Select(r => r.Call).Should().Equal("WD8DFW");

        operate.Apply(idle with { Contact = Calling("WD8DFW") }, [], 0);
        operate.Line.Select(r => r.Call).Should().Equal("W9TJP");

        operate.Apply(idle with { Contact = Calling("K5UZI") }, [], 0);
        operate.Line.Select(r => r.Call).Should().Equal("W9TJP", "WD8DFW");
        operate.Repeats.Should().BeEmpty();

        operate.Apply(idle with { Contact = Calling("K5UZI", ContactOutcome.Abandoned) }, [], 0);
        operate.Line.Select(r => r.Call).Should().Equal("W9TJP", "WD8DFW");
        operate.Repeats.Select(r => r.Call).Should().Equal("K5UZI");
        operate.ListUpdated.Should().BeFalse("nothing re-ranked; only the contact changed");
    }

    [Fact]
    public void Apply_SelectedStationGoesIntoContact_SelectionAndDetailsClose()
    {
        var rank = new RankResult([Ranked("W9TJP", NeedTag.NewCall), Ranked("WD8DFW", NeedTag.NewCall)], [], [], []);
        var idle = new SessionSnapshot { Mode = Mode.Ft8, Rank = rank };
        var operate = Build(idle);
        operate.RowClicked(operate.Line[0], showDetails: true);
        operate.CompleteClick();
        operate.Details!.Call.Should().Be("W9TJP");

        operate.Apply(idle with { Contact = Calling("W9TJP") }, [], 0);

        operate.Selected.Should().BeNull();
        operate.Details.Should().BeNull();
    }

    [Fact]
    public void WithoutContact_NoContact_ReturnsSameList()
    {
        IReadOnlyList<RankedStation> list = [Ranked("W9TJP", NeedTag.NewCall)];

        OperateViewModel.WithoutContact(list, new SessionSnapshot { Mode = Mode.Ft8 }).Should().BeSameAs(list);
    }

    [Fact]
    public void Apply_NothingPicked_SelectsNoRow()
    {
        var s = new SessionSnapshot { Mode = Mode.Ft8, Rank = new RankResult([Ranked("W9TJP", NeedTag.NewCall), Ranked("WD8DFW", NeedTag.NewCall)], [], [], []) };

        var operate = Build(s);

        operate.Selected.Should().BeNull();
        operate.Line.Should().OnlyContain(r => !r.IsSelected);
    }

    [Fact]
    public void RowClicked_InContact_SelectsAnotherStation()
    {
        var s = new SessionSnapshot
        {
            Mode = Mode.Ft8,
            Contact = Calling("W9TJP"),
            Rank = new RankResult([Ranked("W9TJP", NeedTag.NewCall), Ranked("WD8DFW", NeedTag.NewCall)], [], [], []),
        };
        var operate = Build(s);

        operate.RowClicked(operate.Line[0]);

        operate.Line.Select(r => r.Call).Should().Equal("WD8DFW");
        operate.Line[0].IsSelected.Should().BeTrue();
    }

    [Fact]
    public void RowClicked_OffTheCall_SelectsWithoutDetails()
    {
        var s = new SessionSnapshot
        {
            Mode = Mode.Ft8,
            Rank = new RankResult([Ranked("W9TJP", NeedTag.NewCall), Ranked("WD8DFW", NeedTag.NewCall)], [], [], []),
        };
        var operate = Build(s);

        operate.RowClicked(operate.Line[1]);
        operate.CompleteClick();

        operate.Selected.Should().BeSameAs(operate.Line[1]);
        operate.Details.Should().BeNull();
    }

    [Fact]
    public void RowClicked_OnTheCallThenAnotherRow_OpensDetailsAndFollowsSelection()
    {
        var s = new SessionSnapshot
        {
            Mode = Mode.Ft8,
            Rank = new RankResult([Ranked("W9TJP", NeedTag.NewCall), Ranked("WD8DFW", NeedTag.NewCall)], [], [], []),
        };
        var operate = Build(s);

        operate.RowClicked(operate.Line[0], showDetails: true);
        operate.CompleteClick();
        operate.Details!.Call.Should().Be("W9TJP");
        operate.RowClicked(operate.Line[1]);
        operate.CompleteClick();
        operate.Details!.Call.Should().Be("WD8DFW");
        operate.ToggleDetails();
        operate.Details.Should().BeNull();
    }
}
