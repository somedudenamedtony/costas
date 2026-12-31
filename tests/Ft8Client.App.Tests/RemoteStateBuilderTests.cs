// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.

using Ft8Client.App.Engine;
using Ft8Client.App.Remote;
using Ft8Client.Core;
using Ft8Client.Core.Decoding;
using Ft8Client.Core.Logbook;
using Ft8Client.Core.Messages;
using Ft8Client.Core.Neighbours;
using Ft8Client.Core.Pileups;
using Ft8Client.Core.Contacts;
using Ft8Client.Core.Ranking;
using Ft8Client.Core.Stations;
using Ft8Client.Core.Time;
using Ft8Client.Core.Transmit;

namespace Ft8Client.App.Tests;

public class RemoteStateBuilderTests
{
    private static readonly DateTime Now = new(2026, 10, 12, 20, 31, 6, DateTimeKind.Utc);
    private static readonly RemoteContext Ctx = new() { Bands = m => m == Mode.Ft8 ? ["40m", "20m"] : ["20m"] };

    private static RankedStation Ranked(string call, NeedTag need, bool callable, StationState state = StationState.CallingCq, WatchReason? reason = null) =>
        new(new Station { Call = call, LastHeardUtc = Now.AddSeconds(-20), LastHeardEndUtc = Now.AddSeconds(-20), State = state, CqStreak = 1, LastSnr = -8 },
            new NeedResult(need, 1), new HearsYou(HearsYouKind.None), Chance.Good, callable, reason);

    private static RawDecodeLine Line(string text, bool toMe = false, bool tx = false) =>
        new(new Decode(Now.AddSeconds(-6), -10, 0.1, 1200, text, false), MessageParser.Parse(text), "Canada", toMe, tx);

    private static SessionSnapshot Snap()
    {
        var line = Ranked("VE7XYZ", NeedTag.NewGrid, true);
        var worked = new[] { Ranked("N0XYZ", NeedTag.Worked, false, StationState.InContact, new WatchReason(WatchReasonKind.InContact, "K1AA")),
                             Ranked("W1AW", NeedTag.Worked, true) };
        var watching = Ranked("JA1ABC", NeedTag.NewCountry, false, StationState.InContact, new WatchReason(WatchReasonKind.InContact, "K6XX"));
        return new SessionSnapshot
        {
            MyCall = "W7LIT",
            Band = "20m",
            Mode = Mode.Ft8,
            DialHz = 14_074_000,
            Rank = new RankResult([line], [watching], worked, []),
            Stations = [line.Station, worked[0].Station, worked[1].Station, watching.Station],
            RawDecodes = [Line("CQ VE7XYZ CN89"), Line("W7LIT K5ABC EM10", toMe: true), Line("CQ W7LIT DN40", tx: true)],
            Tonight = [new TonightContact("VE3AAA", "20m", Now.AddMinutes(-30), NeedTag.NewCall, "FT8"), new TonightContact("EA8XX", "40m", Now.AddMinutes(-10), NeedTag.NewCountry, "PSK31")],
            TxOffsetHz = 1200,
            TxOffsetAuto = false,
        };
    }

    [Fact]
    public void Build_Lists_CarryTheOperateColumns()
    {
        var s = RemoteStateBuilder.Build(Snap(), Now, Ctx, "you", null);

        s.Line.Should().ContainSingle().Which.Should().Match<RemoteStation>(r => r.Call == "VE7XYZ" && r.Button == "Call" && r.Chance == "Good" && r.ChanceReason == "no reports yet" && r.LastHeard == "20 seconds ago");
        s.Repeats.Select(r => r.Call).Should().Equal("W1AW", "N0XYZ");
        s.Repeats[1].Button.Should().BeEmpty();
        s.Watching.Should().ContainSingle().Which.Reason.Should().NotBeEmpty();
    }

    private static Ft8Client.Core.Contacts.ContactView InContactWith(string call, Ft8Client.Core.Contacts.ContactOutcome outcome = Ft8Client.Core.Contacts.ContactOutcome.InProgress) =>
        new(call, "CN89", Ft8Client.Core.Contacts.ContactFlow.AnswerCq, outcome, null, null,
            [new Ft8Client.Core.Contacts.ContactStep(true, $"{call} W7LIT DN40", Ft8Client.Core.Contacts.StepState.Now, 0, null)], false, false, string.Empty);

    [Fact]
    public void Build_InContact_LeavesThatStationOutOfLineAndRepeats()
    {
        RemoteStateBuilder.Build(Snap() with { Contact = InContactWith("VE7XYZ") }, Now, Ctx, "you", null).Line.Should().BeEmpty();
        RemoteStateBuilder.Build(Snap() with { Contact = InContactWith("W1AW") }, Now, Ctx, "you", null).Repeats.Select(r => r.Call).Should().Equal("N0XYZ");
    }

    [Fact]
    public void Build_ContactAbandoned_StationStillListed()
    {
        var s = RemoteStateBuilder.Build(Snap() with { Contact = InContactWith("VE7XYZ", Ft8Client.Core.Contacts.ContactOutcome.Abandoned) }, Now, Ctx, "you", null);

        s.Line.Select(r => r.Call).Should().Equal("VE7XYZ");
    }

    [Fact]
    public void Build_JustLoggedBeforeNextDecode_StationLeftOut()
    {
        var logged = new LoggedContact(1, "VE7XYZ", NeedTag.NewGrid, string.Empty, "20m", Mode.Ft8, -8, -10, Now.AddSeconds(-2));

        RemoteStateBuilder.Build(Snap() with { LastLogged = logged }, Now, Ctx, "you", null).Line.Should().BeEmpty();
        RemoteStateBuilder.Build(Snap() with { LastLogged = logged with { LoggedUtc = Now.AddSeconds(-60) } }, Now, Ctx, "you", null)
            .Line.Select(r => r.Call).Should().Equal(["VE7XYZ"], "heard after that log");
    }

    [Fact]
    public void Build_ShowRepeatsOff_SendsNoRepeats()
    {
        var s = RemoteStateBuilder.Build(Snap(), Now, Ctx with { ShowRepeats = false }, "you", null);

        s.ShowRepeats.Should().BeFalse();
        s.Repeats.Should().BeEmpty();
        s.Line.Should().ContainSingle();
    }

    [Fact]
    public void Build_Summary_CarriesTheFiguresAndNoBandAdvice()
    {
        var snap = Snap() with
        {
            Summary = new BandSummary { Band = "17m", StationsHeard = 36, Countries = 6, CallingCq = 3, YouNeed = 35, HeardFrom = new Dictionary<string, int>() },
        };

        var s = RemoteStateBuilder.Build(snap, Now, Ctx, "you", null);
        var json = System.Text.Json.JsonSerializer.Serialize(s.Summary, new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web));

        s.Summary!.Title.Should().Be("17 m right now");
        (s.Summary.StationsHeard, s.Summary.Countries, s.Summary.CallingCq, s.Summary.YouNeed).Should().Be(("36", "6", "3", "35"));
        json.Should().NotContain("advice").And.NotContain("closing", "the band advice line was removed from the phone too");
    }

    [Fact]
    public void Build_StationWithCallers_RowCarriesCallingTag()
    {
        var pile = new Pileup
        {
            Target = "VE7XYZ",
            CallersSlotUtc = Now.AddSeconds(-6),
            Callers = [new PileupCaller("W6ABC", Now.AddSeconds(-6), -5, 1400), new PileupCaller("K7XYZ", Now.AddSeconds(-6), -9, 1500)],
        };
        var snap = Snap() with { Pileups = new Dictionary<string, Pileup> { ["VE7XYZ"] = pile } };

        var s = RemoteStateBuilder.Build(snap, Now, Ctx, "you", null);

        s.Line.Single().Calling.Should().Be("2 calling");
        s.Repeats.Should().OnlyContain(r => r.Calling.Length == 0);
    }

    [Fact]
    public void Build_FoxInLine_RowCarriesFoxFlag()
    {
        var fox = Ranked("KH1X", NeedTag.NewCountry, true);
        fox = fox with { Station = fox.Station with { RunsFox = true } };
        var snap = Snap() with { Rank = new RankResult([fox], [], [], []), Stations = [fox.Station] };

        var s = RemoteStateBuilder.Build(snap, Now, Ctx, "you", null);

        s.Line.Single().Fox.Should().BeTrue();
        RemoteStateBuilder.Build(Snap(), Now, Ctx, "you", null).Line.Single().Fox.Should().BeFalse();
    }

    [Fact]
    public void Build_HoundContact_CarriesChipAndBannerWithoutCaptionSuffix()
    {
        var c = new Ft8Client.Core.Contacts.ContactView("KH1X", "AJ10", Ft8Client.Core.Contacts.ContactFlow.Hound, Ft8Client.Core.Contacts.ContactOutcome.InProgress, null, null,
            [new Ft8Client.Core.Contacts.ContactStep(true, "KH1X W7LIT DN40", Ft8Client.Core.Contacts.StepState.Now, 0, null)], false, false, string.Empty)
            { DxOffsetHz = 420 };
        var snap = Snap() with { Contact = c };

        var s = RemoteStateBuilder.Build(snap, Now, Ctx, "you", null);

        s.Contact!.Hound.Should().BeTrue();
        s.Contact.Caption.Should().Be("Calling", "the chip says Hound mode, so the caption does not repeat it");
        s.Contact.HoundLine.Should().StartWith("Fox at 420 Hz · You call at 1200 Hz, every slot");
        s.Contact.HoundNote.Should().Contain("every slot");
    }

    private static Ft8Client.Core.Contacts.ContactView BusyStop() =>
        new("N8WCR", "EN81", Ft8Client.Core.Contacts.ContactFlow.AnswerCq, Ft8Client.Core.Contacts.ContactOutcome.AnsweredOther, null, null,
            [new Ft8Client.Core.Contacts.ContactStep(true, "N8WCR W7LIT DN40", Ft8Client.Core.Contacts.StepState.Done, 1, Now.AddSeconds(-30))],
            false, false, "N8WCR answered K1ABC instead. Stopped calling.") { OtherCall = "K1ABC" };

    [Fact]
    public void Build_StoppedBecauseBusy_OffersTheBusyChoices()
    {
        var s = RemoteStateBuilder.Build(Snap() with { Contact = BusyStop() }, Now, Ctx, "you", null);

        s.Contact!.BusyChoices.Should().BeTrue();
        s.Contact.WhenFreeSet.Should().BeFalse();
        s.Contact.Subline.Should().Be("N8WCR answered K1ABC instead. Stopped calling.");
    }

    [Fact]
    public void Build_BusyStationMarked_SaysSoUnderTheReason()
    {
        var snap = Snap() with { Contact = BusyStop(), CallWhenFree = ["N8WCR"], Followed = ["N8WCR"] };

        var s = RemoteStateBuilder.Build(snap, Now, Ctx, "you", null);

        s.Contact!.WhenFreeSet.Should().BeTrue();
        s.Contact.Subline.Should().Be("N8WCR answered K1ABC instead. Stopped calling. Calling N8WCR when it is free · Pinned.");
    }

    [Fact]
    public void Build_ContactInProgress_NoBusyChoices()
    {
        var c = BusyStop() with { Outcome = Ft8Client.Core.Contacts.ContactOutcome.InProgress, OtherCall = null };

        RemoteStateBuilder.Build(Snap() with { Contact = c }, Now, Ctx, "you", null).Contact!.BusyChoices.Should().BeFalse();
    }

    [Fact]
    public void Build_Decodes_NewestFirstWithKinds()
    {
        var s = RemoteStateBuilder.Build(Snap(), Now, Ctx, "you", null);

        s.Decodes.Select(d => d.Kind).Should().Equal("tx", "me", "cq");
        s.Decodes[0].Sender.Should().BeNull();
        s.Decodes[2].Sender.Should().Be("VE7XYZ");
    }

    [Fact]
    public void Build_Decodes_CarryWhyTheSenderIsNeeded()
    {
        var snap = Snap() with
        {
            RawDecodes = [Line("CQ VE7XYZ CN89"), Line("CQ W1AW FN31"), Line("K6XX JA1ABC PM95"), Line("CQ ZZ9ZZZ AA00"), Line("CQ W7LIT DN40", tx: true)],
        };

        var s = RemoteStateBuilder.Build(snap, Now, Ctx, "you", null);

        // Newest first: mine, then the stranger, the needed watcher, the worked station and the needed grid.
        s.Decodes.Select(d => d.Needed).Should().Equal(false, false, true, false, true);
        s.Decodes[4].Need.Should().NotBeEmpty("VE7XYZ is a new grid, so the line shows why, as on the desk");
        s.Decodes[2].Need.Should().NotBeEmpty();
        s.Decodes[3].Need.Should().Be("Worked before", "the desk tags a worked station the same way");
        s.Decodes[1].Need.Should().BeEmpty("the station list knows nothing about ZZ9ZZZ");
        s.Decodes[0].Need.Should().BeEmpty("my own transmission is never needed");
    }

    [Fact]
    public void Build_Decodes_SlotTimeInFt8AndClockTimeInRtty()
    {
        RemoteStateBuilder.Build(Snap(), Now, Ctx, "you", null).Decodes[0].Utc.Should().Be("203100");

        var rtty = Snap() with { Mode = Mode.Rtty, RawDecodes = [Line("CQ CQ DE VE7XYZ VE7XYZ K") with { Mode = Mode.Rtty }] };
        RemoteStateBuilder.Build(rtty, Now, Ctx, "you", null).Decodes.Single().Utc.Should().Be("20:31:00");
    }

    [Fact]
    public void Build_Modes_ListEveryModeWithFrequencies()
    {
        RemoteStateBuilder.Build(Snap(), Now, Ctx, "you", null).Modes.Should().Equal("FT8", "FT4", "FT2", "PSK31", "PSK63", "RTTY", "WSPR");

        // A mode with no frequencies in the table is left out, as it cannot be switched to; the mode in use always shows.
        var ctx = Ctx with { Bands = m => m is Mode.Ft8 or Mode.Rtty ? ["20m"] : [] };
        RemoteStateBuilder.Build(Snap(), Now, ctx, "you", null).Modes.Should().Equal("FT8", "RTTY");
        RemoteStateBuilder.Build(Snap() with { Mode = Mode.Psk63 }, Now, ctx, "you", null).Modes.Should().Equal("FT8", "PSK63", "RTTY");
    }

    [Fact]
    public void Build_Tonight_NewestFirst()
    {
        var s = RemoteStateBuilder.Build(Snap(), Now, Ctx, "you", null);

        s.TonightTitle.Should().Be("Worked this session · 2");
        s.Tonight.Select(t => t.Call).Should().Equal("EA8XX", "VE3AAA");
        s.Tonight[0].Band.Should().Be("40 m PSK31");
        s.Tonight[1].Band.Should().Be("20 m FT8");
    }

    [Fact]
    public void Build_BandAndOffset_FromSnapshotAndContext()
    {
        var s = RemoteStateBuilder.Build(Snap(), Now, Ctx, "you", null);

        s.Band.Should().Be("20m");
        s.Mode.Should().Be("FT8");
        s.Bands.Select(b => b.Name).Should().Equal("40 m", "20 m");
        s.CanChangeBand.Should().BeTrue();
        s.Offset.Should().StartWith("Manual · ");
        s.OffsetHz.Should().Be(1200);
        s.SlotLabel.Should().Be("Receiving");
        s.SlotLengthMs.Should().Be(15_000);
        s.SlotIntoMs.Should().Be(6_000);
    }

    [Fact]
    public void Build_Transmitting_CannotChangeBandAndCountsDownTheSlot()
    {
        var s = RemoteStateBuilder.Build(Snap() with { Transmitting = true }, Now, Ctx, "you", null);

        s.CanChangeBand.Should().BeFalse();
        s.SlotLabel.Should().Be("Transmitting");
        s.SlotLengthMs.Should().Be(15_000);
    }

    [Fact]
    public void Build_AudioEndedInTransmitSlot_StillTransmitSlot()
    {
        var s = RemoteStateBuilder.Build(Snap() with { LastTxSlotUtc = SlotMath.SlotStart(Now, Mode.Ft8) }, Now, Ctx, "you", null);

        s.Transmitting.Should().BeFalse();
        s.SlotLabel.Should().Be("Transmitting");
    }

    [Fact]
    public void Build_MeterWarning_ShownWithAdvice()
    {
        var s = RemoteStateBuilder.Build(Snap() with { TxMeters = new TxMeterResult(0.1, 3.4, TxMeterLevel.Critical, "Check the antenna.") }, Now, Ctx, "you", null);

        s.Meter.Should().Be("SWR 3.4");
        s.MeterTip.Should().Be("Check the antenna.");
        s.MeterCritical.Should().BeTrue();
    }

    [Fact]
    public void Build_Viewing_CallableStationGetsDetailsAndCallButton()
    {
        var d = RemoteStateBuilder.Build(Snap(), Now, Ctx, "you", "VE7XYZ").Details;

        d.Should().NotBeNull();
        d!.Call.Should().Be("VE7XYZ");
        d.Button.Should().Be("Call");
        d.Command.Should().Be("call");
        d.Heard.Should().Contain("-08 dB").And.Contain("20 seconds ago");
    }

    [Fact]
    public void Build_ViewingStationNotHeard_NoButton()
    {
        var d = RemoteStateBuilder.Build(Snap(), Now, Ctx, "you", "VK2ABC").Details!;

        d.Button.Should().BeEmpty();
        d.Heard.Should().BeEmpty();
        d.Need.Should().BeEmpty();
    }

    [Fact]
    public void Build_NotViewing_NoDetails()
    {
        RemoteStateBuilder.Build(Snap(), Now, Ctx, "you", null).Details.Should().BeNull();
    }

    [Fact]
    public void Build_JustLogged_SendsNoticeWithTimeLeft()
    {
        var logged = new LoggedContact(3, "W9TJP", NeedTag.NewCall, "Indiana, USA", "20m", Mode.Ft8, -12, -8, Now.AddSeconds(-2), PowerWatts: "25");

        var l = RemoteStateBuilder.Build(Snap() with { LastLogged = logged }, Now, Ctx, "you", null).Logged!;

        l.Id.Should().Be(3);
        l.Call.Should().Be("W9TJP");
        l.Need.Should().Be("New call");
        l.Line.Should().Be("Sent -12 · Received -08 · Indiana, USA · 25 W");
        l.MsLeft.Should().Be(3000);
    }

    [Fact]
    public void Build_LoggedLongAgo_SendsNoNotice()
    {
        var logged = new LoggedContact(3, "W9TJP", NeedTag.NewCall, "", "20m", Mode.Ft8, -12, -8, Now.AddSeconds(-6));

        RemoteStateBuilder.Build(Snap() with { LastLogged = logged }, Now, Ctx, "you", null).Logged.Should().BeNull();
    }

    [Fact]
    public void Build_Quiet_SendsTheDesksLineAndButton()
    {
        var snap = Snap() with { Quiet = new QuietReadout(QuietCause.DialOff, "No decodes: the dial is on 14.090, not the usual FT8 frequency for 20 m.", 14_074_000) };
        var s = RemoteStateBuilder.Build(snap, Now, Ctx, "you", null);

        s.Quiet.Should().Be("No decodes: the dial is on 14.090, not the usual FT8 frequency for 20 m.");
        s.QuietGo.Should().Be("Go to 14.074");
    }

    [Fact]
    public void Build_QuietWhileTransmitting_NoButton()
    {
        var snap = Snap() with { Transmitting = true, Quiet = new QuietReadout(QuietCause.DialOff, "No decodes: the dial is on 14.090.", 14_074_000) };
        var s = RemoteStateBuilder.Build(snap, Now, Ctx, "you", null);

        s.Quiet.Should().NotBeNull();
        s.QuietGo.Should().BeNull();
    }

    [Fact]
    public void Build_NotQuiet_NoLine()
    {
        var s = RemoteStateBuilder.Build(Snap(), Now, Ctx, "you", null);

        s.Quiet.Should().BeNull();
        s.QuietGo.Should().BeNull();
    }

    // Two pinned stations: one calling CQ (callable), one busy in a contact and marked Call when free.
    private static SessionSnapshot Pinning()
    {
        var free = Ranked("K1PIN", NeedTag.NewCall, true);
        var busy = Ranked("K2BUSY", NeedTag.NewCountry, false, StationState.InContact, new WatchReason(WatchReasonKind.InContact, "K6XX"));
        var snap = Snap();
        return snap with
        {
            Rank = snap.Rank with { Following = [free, busy] },
            Stations = [.. snap.Stations, free.Station, busy.Station],
            Followed = ["K1PIN", "K2BUSY"],
            CallWhenFree = ["K2BUSY"],
        };
    }

    [Fact]
    public void Build_Pinned_InTheOrderPinnedWithTheDesksButtons()
    {
        var s = RemoteStateBuilder.Build(Pinning(), Now, Ctx, "you", null);

        s.Pinned.Select(p => p.Call).Should().Equal("K1PIN", "K2BUSY");
        var free = s.Pinned[0];
        free.Button.Should().Be("Call");
        free.CanMarkFree.Should().BeFalse();
        free.Db.Should().Be("-08");
        free.LastHeard.Should().NotBeEmpty();
        var busy = s.Pinned[1];
        busy.Button.Should().BeEmpty("a busy station offers Call when free instead, as on the desk");
        busy.CanMarkFree.Should().BeTrue();
        busy.CallWhenFree.Should().BeTrue();
        busy.Status.Should().EndWith(" · calling when free");
        busy.InContact.Should().BeFalse();
    }

    [Fact]
    public void Build_PinnedBusyWithCallBusyStations_OffersCallBesideCallWhenFree()
    {
        var s = RemoteStateBuilder.Build(Pinning() with { CallBusyStations = true }, Now, Ctx, "you", null);

        var busy = s.Pinned[1];
        busy.Button.Should().Be("Call");
        busy.CanMarkFree.Should().BeTrue();
        s.Pinned[0].Button.Should().Be("Call");
    }

    [Fact]
    public void Build_WatchingWithCallBusyStations_RowsCarryCall()
    {
        var s = RemoteStateBuilder.Build(Snap() with { CallBusyStations = true }, Now, Ctx, "you", null);

        s.Watching.Should().ContainSingle().Which.Button.Should().Be("Call");
    }

    [Fact]
    public void Build_WatchingWithoutCallBusyStations_RowsHaveNoCall()
    {
        var s = RemoteStateBuilder.Build(Snap() with { CallBusyStations = false }, Now, Ctx, "you", null);

        s.Watching.Should().ContainSingle().Which.Button.Should().BeEmpty();
    }

    [Fact]
    public void Build_PinnedInContact_CallableRowCarriesQueue()
    {
        var snap = Pinning();
        snap = snap with { Contact = InContactWith("W9ZZZ"), CallWhenFree = [] };
        var s = RemoteStateBuilder.Build(snap, Now, Ctx, "you", null);

        s.Pinned[0].Next.Should().Be("next");
        s.Pinned[1].Next.Should().BeEmpty("a busy station has Call when free for the same thing");
    }

    [Fact]
    public void Build_PinnedQueuedInContact_ReadsQueued()
    {
        var snap = Pinning();
        snap = snap with { Contact = InContactWith("W9ZZZ"), CallWhenFree = ["K1PIN"] };

        RemoteStateBuilder.Build(snap, Now, Ctx, "you", null).Pinned[0].Next.Should().Be("queued");
    }

    [Fact]
    public void Build_PinnedNoContact_NoQueue()
    {
        RemoteStateBuilder.Build(Pinning(), Now, Ctx, "you", null).Pinned.Should().OnlyContain(p => p.Next == string.Empty);
    }

    [Fact]
    public void Build_NothingPinned_NoPinnedRows()
    {
        RemoteStateBuilder.Build(Snap(), Now, Ctx, "you", null).Pinned.Should().BeEmpty();
    }

    [Fact]
    public void Build_PinnedQuietOnly_CannotBeMarkedFree()
    {
        // Listed only because it is pinned: a Call when free mark would lapse with it at once, so the row offers Call.
        var snap = Pinning() with { FollowedQuiet = ["K2BUSY"], CallWhenFree = [] };

        var busy = RemoteStateBuilder.Build(snap, Now, Ctx, "you", null).Pinned[1];

        busy.CanMarkFree.Should().BeFalse();
        busy.Button.Should().Be("Call");
    }

    [Fact]
    public void Build_PinnedStationInContactWithMe_MarkedInContact()
    {
        var c = new Ft8Client.Core.Contacts.ContactView("K1PIN", "FN31", Ft8Client.Core.Contacts.ContactFlow.AnswerCq, Ft8Client.Core.Contacts.ContactOutcome.InProgress, null, null,
            [new Ft8Client.Core.Contacts.ContactStep(true, "K1PIN W7LIT DN40", Ft8Client.Core.Contacts.StepState.Now, 0, null)], false, false, string.Empty);

        var s = RemoteStateBuilder.Build(Pinning() with { Contact = c }, Now, Ctx, "you", null);

        s.Pinned[0].InContact.Should().BeTrue();
        s.Pinned[1].InContact.Should().BeFalse();
    }

    [Fact]
    public void Build_PinnedWithCallers_CarriesTheTag()
    {
        var snap = Pinning();
        var pile = new Pileup { Target = "K1PIN", Callers = [new PileupCaller("N0AA", Now.AddSeconds(-15), -12, 1400)], CallersSlotUtc = Now.AddSeconds(-15) };
        snap = snap with { Pileups = new Dictionary<string, Pileup> { ["K1PIN"] = pile } };

        RemoteStateBuilder.Build(snap, Now, Ctx, "you", null).Pinned[0].Calling.Should().NotBeEmpty();
    }

    [Fact]
    public void Build_NotInContact_RowsCallAtOnce()
    {
        var s = RemoteStateBuilder.Build(Snap(), Now, Ctx, "you", null);

        s.Line[0].Button.Should().Be("Call");
        s.Line[0].Next.Should().BeEmpty();
        s.Repeats.Should().OnlyContain(r => r.Next.Length == 0);
        s.Repeats.Single(r => r.Call == "N0XYZ").Button.Should().BeEmpty("a busy repeat cannot be called now");
    }

    [Fact]
    public void Build_InContact_RowsOfferCallNext()
    {
        var snap = Snap() with { Contact = new ContactView("K1ABC", "FN42", ContactFlow.CalledCq, ContactOutcome.InProgress, null, null, [], false, false, string.Empty) };

        var s = RemoteStateBuilder.Build(snap, Now, Ctx, "you", null);

        s.Line[0].Button.Should().Be("Call", "Call still calls at once");
        s.Line[0].Next.Should().Be("next");
        s.Repeats.Single(r => r.Call == "N0XYZ").Next.Should().Be("next", "a busy station can be queued and is called once free");
        s.Repeats.Single(r => r.Call == "N0XYZ").Button.Should().BeEmpty();
    }

    [Fact]
    public void Build_InContactWithQueuedStation_RowReadsQueued()
    {
        var snap = Snap() with
        {
            Contact = new ContactView("K1ABC", "FN42", ContactFlow.CalledCq, ContactOutcome.InProgress, null, null, [], false, false, string.Empty),
            CallWhenFree = ["VE7XYZ"],
        };

        var s = RemoteStateBuilder.Build(snap, Now, Ctx, "you", null);

        s.Line[0].Button.Should().Be("Call");
        s.Line[0].Next.Should().Be("queued");
    }

    [Fact]
    public void Build_ContactHeldAfterFirstEsc_RowsCallAtOnce()
    {
        var snap = Snap() with
        {
            Contact = new ContactView("K1ABC", "FN42", ContactFlow.CalledCq, ContactOutcome.InProgress, null, null, [], false, false, string.Empty) { Held = true },
        };

        var s = RemoteStateBuilder.Build(snap, Now, Ctx, "you", null);

        s.Line[0].Button.Should().Be("Call");
        s.Line[0].Next.Should().BeEmpty();
    }

    [Theory]
    [InlineData(Mode.Psk31)]
    [InlineData(Mode.Rtty)]
    public void Build_KeyboardModeInContact_NoCallNext(Mode mode)
    {
        var snap = Snap() with
        {
            Mode = mode,
            Contact = new ContactView("K1ABC", "FN42", ContactFlow.CalledCq, ContactOutcome.InProgress, null, null, [], false, false, string.Empty),
        };

        RemoteStateBuilder.Build(snap, Now, Ctx, "you", null).Line.Should().OnlyContain(r => r.Next.Length == 0);
    }

    [Fact]
    public void Build_WatchingMarkedCallWhenFree_CarriesTheMarkAndStaysPastTheRowLimit()
    {
        var watching = Enumerable.Range(0, RemoteStateBuilder.MaxRows + 2)
            .Select(i => Ranked($"K{i}AA", NeedTag.NewCall, false, StationState.InContact, new WatchReason(WatchReasonKind.InContact, "K6XX")))
            .ToList();
        var last = watching[^1].Station.Call;
        var snap = Snap();
        snap = snap with { Rank = snap.Rank with { Watching = watching }, CallWhenFree = [last] };

        var s = RemoteStateBuilder.Build(snap, Now, Ctx, "you", null);

        s.Watching.Should().HaveCount(RemoteStateBuilder.MaxRows + 1);
        s.Watching[^1].Call.Should().Be(last);
        s.Watching[^1].CallWhenFree.Should().BeTrue();
        s.Watching.Take(RemoteStateBuilder.MaxRows).Should().OnlyContain(w => !w.CallWhenFree);
    }

    [Theory]
    [InlineData(Mode.Ft8, true, true, true)]
    [InlineData(Mode.Ft4, false, true, false)]
    [InlineData(Mode.Rtty, false, false, false)]
    [InlineData(Mode.Psk31, false, false, false)]
    public void Build_AutoCall_OfferedInFt8AndFt4(Mode mode, bool on, bool offered, bool shownOn)
    {
        var s = RemoteStateBuilder.Build(Snap() with { Mode = mode, AutoCall = on }, Now, Ctx, "you", null);

        s.CanAutoCall.Should().Be(offered);
        s.AutoCall.Should().Be(shownOn);
    }

    [Fact]
    public void Build_DetailsOfPinnedStation_OffersUnpin()
    {
        var d = RemoteStateBuilder.Build(Pinning(), Now, Ctx, "you", "K1PIN").Details!;

        d.Pinned.Should().BeTrue();
        d.CanPin.Should().BeTrue();
    }

    [Fact]
    public void Build_DetailsOfHeardStation_OffersPin()
    {
        var d = RemoteStateBuilder.Build(Snap(), Now, Ctx, "you", "VE7XYZ").Details!;

        d.Pinned.Should().BeFalse();
        d.CanPin.Should().BeTrue();
    }

    [Fact]
    public void Build_DetailsOfStationNotHeard_NoPin()
    {
        // Only a station heard on this band can be pinned, as on the desk.
        var d = RemoteStateBuilder.Build(Snap(), Now, Ctx, "you", "VK2ABC").Details!;

        d.CanPin.Should().BeFalse();
    }

    [Fact]
    public void Build_StationMarkedCallWhenFree_HaltIsArmed()
    {
        RemoteStateBuilder.Build(Snap(), Now, Ctx, "you", null).CallWhenFreeArmed.Should().BeFalse();

        var snap = Snap() with { CallWhenFree = ["K1ABC"] };

        RemoteStateBuilder.Build(snap, Now, Ctx, "you", null).CallWhenFreeArmed.Should().BeTrue();
    }
}
