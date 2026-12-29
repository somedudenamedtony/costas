// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.

using Ft8Client.App.Services;
using Ft8Client.App.ViewModels;
using Ft8Client.Core;
using Ft8Client.Core.Logbook;
using Ft8Client.Core.Stations;
using Ft8Client.Core.Time;
using Ft8Client.Data.Journal;
using Ft8Client.Data.Reference;

namespace Ft8Client.App.Tests;

public sealed class AwardsViewModelTests : IDisposable
{
    private static readonly DateTime Now = new(2026, 10, 12, 18, 0, 0, DateTimeKind.Utc);
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "ft8aw-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, true);
    }

    private HeardHistoryService History(params (DateTime Utc, long Dial, string Message)[] lines)
    {
        var j = new DecodeJournal(_dir);
        foreach (var (utc, dial, msg) in lines) j.Append(utc, [DecodeJournal.Format(utc, dial, false, "FT8", -10, 0.1, 1200, msg)]);
        return new HeardHistoryService(_dir, ReferenceData.LoadCountries(), new ManualClock(Now));
    }

    private static DateTime At(int day, int hour) => new(2026, 10, day, hour, 15, 0, DateTimeKind.Utc);

    [Fact]
    public async Task Refresh_WithHistory_ListsHeardCountriesFirstWithSentence()
    {
        var history = History((At(1, 13), 14_074_000, "CQ JT1AA ON47"), (At(2, 14), 14_074_000, "CQ JT1AA ON47"));
        await history.Refresh();
        var log = LogIndex.Build([new LogContact("JA1AAA", "20m", "FT8", "PM95", "JA", null, true, Now)]);
        var vm = new AwardsViewModel(() => log, ReferenceData.LoadCountries(), history, () => Now, a => a());

        vm.Refresh();

        vm.Cards.Select(c => c.Title).Should().Equal("DXCC", "WAS", "WAZ", "VUCC");
        vm.Cards[0].Headline.Should().Be("1 worked · 1 confirmed");
        vm.Needed[0].Name.Should().Be("Mongolia");
        vm.Needed[0].Heard.Should().BeTrue();
        vm.Needed[0].When.Should().Be("Heard 2 times, always on 20 m between 13:00 and 15:00 UTC, last heard 2 Oct.");
        vm.Needed.Should().NotContain(n => n.Name == "Japan");
        vm.Needed[1].When.Should().Be("Not heard in your decodes yet.");
    }

    [Fact]
    public async Task SelectedScope_Band_ListsCountriesMissingOnThatBand()
    {
        var history = History();
        await history.Refresh();
        var log = LogIndex.Build([new LogContact("JA1AAA", "20m", "FT8", "PM95", "JA", null, false, Now)]);
        var vm = new AwardsViewModel(() => log, ReferenceData.LoadCountries(), history, () => Now, a => a());
        vm.Refresh();

        vm.SelectedScope = "40 m";
        vm.Needed.Should().Contain(n => n.Name == "Japan");

        vm.SelectedScope = "20 m";
        vm.Needed.Should().NotContain(n => n.Name == "Japan");
        vm.IncludeUnconfirmed = true;
        vm.Needed.Should().Contain(n => n.Name == "Japan" && n.Detail.EndsWith("worked, not confirmed"));
    }

    [Fact]
    public async Task Describe_WithName_StartsWithCountry()
    {
        var history = History((At(3, 9), 7_074_000, "K1ABC JT1AA -05"));
        await history.Refresh();

        history.Describe("JT", withName: true).Should().Be("Mongolia: heard once, on 40 m at 09:15 UTC on 3 Oct.");
        history.Describe("JA").Should().BeNull();
    }

    [Fact]
    public async Task RefreshIfOlderThan_Fresh_DoesNotReadAgain()
    {
        var history = History();
        await history.Refresh();
        var first = history.Current;

        await history.RefreshIfOlderThan(HeardHistoryService.MaxAge);

        history.Current.Should().BeSameAs(first);
    }

    [Fact]
    public void StationDetails_HeardHistorySet_ShowsSentence()
    {
        var countries = ReferenceData.LoadCountries();
        var station = new Station { Call = "JT1AA", Entity = countries.Lookup("JT1AA") };
        try
        {
            StationDetailsViewModel.HeardHistory = (call, key) => key == "JT" ? "Mongolia: heard 6 times." : null;

            var d = StationDetailsViewModel.From("JT1AA", station, null, null, DistanceUnit.Miles, Now);

            d.Heard.Should().Be("Mongolia: heard 6 times.");
            d.HasHeard.Should().BeTrue();
        }
        finally
        {
            StationDetailsViewModel.HeardHistory = null;
        }
    }

    [Fact]
    public void FillClusterSpots_NeededSpotOnOtherBand_ListedWithGoTo_AndOnlyAClickChangesBand()
    {
        var log = LogIndex.Build([new LogContact("JA1AAA", "20m", "FT8", "PM95", "JA", null, false, Now)]);
        var goes = new List<(string Band, Mode Mode)>();
        var vm = new AwardsViewModel(() => log, ReferenceData.LoadCountries(), new HeardHistoryService(_dir, ReferenceData.LoadCountries(), new ManualClock(Now)),
            () => Now, a => a())
        {
            Working = () => ("20m", Mode.Ft8),
            Frequencies = ReferenceData.LoadFrequencies(),
            GoToBand = (b, m) => goes.Add((b, m)),
        };
        var spots = Core.Cluster.ClusterSpots.Empty.With(
        [
            new Core.Cluster.ClusterSpot("JA1XYZ", 21_074_000, "DL1ABC", "FT8 -12dB", Now.AddMinutes(-4)),
            new Core.Cluster.ClusterSpot("JA2XYZ", 14_074_000, "DL1ABC", "FT8", Now.AddMinutes(-2)),
            new Core.Cluster.ClusterSpot("VK2XYZ", 21_025_000, "DL1ABC", "CW", Now.AddMinutes(-1)),
        ], Now);

        vm.SetClusterSpots(spots, on: true);

        var row = vm.ClusterSpots.Should().ContainSingle("Japan is worked on 20 m and the VK spot is CW").Subject;
        row.Call.Should().Be("JA1XYZ");
        row.Need.Should().Be("New DXCC 15 m");
        row.Spotted.Should().Be("21074.0 · Spotted 4 min ago on 15 m by DL1ABC · FT8 -12dB");
        row.GoText.Should().Be("Go to 15 m");
        goes.Should().BeEmpty("spots never change band on their own");

        vm.GoToClusterCommand.Execute(row);

        goes.Should().Equal(("15m", Mode.Ft8));
    }

    [Fact]
    public void SetClusterSpots_Off_SaysHowToTurnOn()
    {
        var vm = new AwardsViewModel(() => LogIndex.Empty, ReferenceData.LoadCountries(),
            new HeardHistoryService(_dir, ReferenceData.LoadCountries(), new ManualClock(Now)), () => Now, a => a());

        vm.SetClusterSpots(Core.Cluster.ClusterSpots.Empty, on: false);

        vm.ClusterSpots.Should().BeEmpty();
        vm.ClusterText.Should().Contain("Settings > Who to call > DX cluster");
    }

    [Theory]
    [InlineData(ConfirmationSource.Lotw, false, "1 worked · 0 confirmed")]
    [InlineData(ConfirmationSource.Lotw, true, "1 worked · 1 confirmed")]
    [InlineData(ConfirmationSource.Any, false, "1 worked · 1 confirmed")]
    [InlineData(ConfirmationSource.Any, true, "1 worked · 1 confirmed")]
    public async Task Refresh_ConfirmedBySetting_DxccCountsOnlyThatSource(ConfirmationSource source, bool lotw, string headline)
    {
        var history = History();
        await history.Refresh();
        // Confirmed but not by LoTW: an eQSL or a paper card.
        var log = LogIndex.Build([new LogContact("JA1AAA", "20m", "FT8", "PM95", "JA", null, true, Now, LotwConfirmed: lotw)], source);
        var vm = new AwardsViewModel(() => log, ReferenceData.LoadCountries(), history, () => Now, a => a());

        vm.Refresh();

        vm.Cards[0].Headline.Should().Be(headline);
    }

    private async Task<AwardsViewModel> Qrz(DateTime now, params LogContact[] contacts)
    {
        var history = History();
        await history.Refresh();
        var log = LogIndex.Build(contacts);
        var vm = new AwardsViewModel(() => log, ReferenceData.LoadCountries(), history, () => now, a => a()) { SelectedMode = ModeGroups.AllModes };
        vm.SelectedProgram = AwardsViewModel.QrzProgram;
        return vm;
    }

    [Fact]
    public async Task SelectedProgram_Qrz_ShowsEveryQrzAwardAndHidesDxccByBand()
    {
        var vm = await Qrz(Now, new LogContact("JA1AAA", "20m", "FT8", "PM95", "JA", null, true, Now, QrzConfirmed: true));

        vm.IsQrz.Should().BeTrue();
        vm.IsArrl.Should().BeFalse();
        vm.Cards.Select(c => c.Title).Should().Equal("DX World Award", "Grid Squared Award", "United States Award", "United States Counties Award",
            "World Continents Award", "Master of Radio Communications", "30 Years of QRZ", "World Radio Friendship Award", "12 Days of QRZ (2025)",
            "250th Anniversary of the United States");
        vm.Cards[0].Headline.Should().Be("1 worked · 1 confirmed");
        vm.Cards[6].Headline.Should().Be("1 logged · 1 confirmed on QRZ");
        vm.QrzNote.Should().StartWith("QRZ only credits contacts its own logbook confirms.");
    }

    [Fact]
    public async Task SelectedProgram_BackToArrl_ShowsArrlCardsAgain()
    {
        var vm = await Qrz(Now, new LogContact("JA1AAA", "20m", "FT8", "PM95", "JA", null, true, Now));

        vm.SelectedProgram = AwardsViewModel.ArrlProgram;

        vm.IsArrl.Should().BeTrue();
        vm.QrzSummary.Should().BeNull();
        vm.Cards.Select(c => c.Title).Should().Equal("DXCC", "WAS", "WAZ", "VUCC");
    }

    [Fact]
    public async Task SelectedProgram_QrzWithNoQrzConfirmations_SaysOnlyLotwCounts()
    {
        // Confirmed by eQSL or a card: no use on QRZ. LoTW counts.
        var vm = await Qrz(Now, new LogContact("JA1AAA", "20m", "FT8", "PM95", "JA", null, true, Now),
            new LogContact("VK2AA", "20m", "FT8", "QF56", "VK", null, true, Now, LotwConfirmed: true));

        vm.QrzNote.Should().StartWith("Your log has no QRZ Logbook confirmations yet.");
        vm.QrzNote.Should().Contain("paid QRZ subscription");
        vm.Cards[0].Headline.Should().Be("2 worked · 1 confirmed");
        vm.Cards[6].Headline.Should().Be("2 logged · 0 confirmed on QRZ");
    }

    [Fact]
    public async Task SelectedProgram_Qrz_ModeFilterStillApplies()
    {
        var vm = await Qrz(Now, new LogContact("JA1AAA", "20m", "SSB", null, "JA", null, true, Now, QrzConfirmed: true));

        vm.SelectedMode = ModeGroups.AllDigital;

        vm.Cards[0].Headline.Should().Be("0 worked · 0 confirmed");
    }

    [Fact]
    public async Task QrzCards_Counties_ExplainContactsWithNoCounty()
    {
        var vm = await Qrz(Now, new LogContact("K1ABC", "20m", "FT8", "FN42", "K", "MA", true, Now, QrzConfirmed: true, County: "MA,Middlesex"),
            new LogContact("K2ABC", "20m", "FT8", "FN31", "K", "NY", false, Now), new LogContact("K3ABC", "20m", "FT8", "FN20", "K", "PA", false, Now));

        var card = vm.Cards.Single(c => c.Title == "United States Counties Award");

        card.Headline.Should().Be("1 worked · 1 confirmed");
        card.Goal.Should().Be("100 confirmed for the award");
        card.Missing.Should().StartWith("2 US contacts have no county in your log");
    }

    [Fact]
    public async Task QrzCards_CountiesPastTheAward_NamesTheNextEndorsement()
    {
        var contacts = Enumerable.Range(0, 120).Select(i => new LogContact("K1ABC", "20m", "FT8", null, "K", null, true, Now, QrzConfirmed: true, County: "TX,C" + i)).ToArray();
        var vm = await Qrz(Now, contacts);

        var card = vm.Cards.Single(c => c.Title == "United States Counties Award");

        card.Goal.Should().Be("Award reached · next endorsement at 250 counties");
        card.HasMissing.Should().BeFalse();
    }

    [Fact]
    public async Task QrzCards_MasterOfRadio_ListsEachContinentAndTheBonusContacts()
    {
        var vm = await Qrz(Now, new LogContact("JA1AAA", "20m", "FT8", null, "JA", null, true, Now, QrzConfirmed: true),
            new LogContact("4U1UN", "20m", "FT8", null, "4U1U", null, false, Now));

        var card = vm.Cards.Single(c => c.Title == "Master of Radio Communications");

        card.Headline.Should().Be("0 of 6 continents reached");
        card.Missing.Should().Contain("Asia 1 of 54").And.Contain("Africa 0 of 76");
        card.Unconfirmed.Should().Be("Bonus contacts: UN HQ (4U1UN) worked, not confirmed · ITU HQ (4U1ITU) not worked");
        card.MissingTip.Should().Contain("Asia: 1 credits worked, 1 confirmed, 54 needed");
    }

    [Fact]
    public async Task QrzCards_TwelveDaysInSeason_ShowsTheRunningEdition()
    {
        var now = new DateTime(2026, 12, 29, 18, 0, 0, DateTimeKind.Utc);
        var vm = await Qrz(now, new LogContact("JA1AAA", "20m", "FT8", null, "JA", null, true, now, QrzConfirmed: true));

        var card = vm.Cards.Single(c => c.Title.StartsWith("12 Days", StringComparison.Ordinal));

        card.Title.Should().Be("12 Days of QRZ (2026)");
        card.About.Should().Be("A confirmed contact on 12 different UTC days between 1 Dec 2026 and 28 Feb 2027.");
        card.Headline.Should().Be("1 day worked · 1 confirmed");
    }

    [Fact]
    public async Task QrzCards_TwelveDaysOutOfSeason_SaysItHasEnded()
    {
        var vm = await Qrz(Now);

        vm.Cards.Single(c => c.Title == "12 Days of QRZ (2025)").About.Should().EndWith("This season has ended; the next starts on 1 December.");
    }

    [Fact]
    public async Task QrzCards_After2027_NoAnniversaryCard()
    {
        var vm = await Qrz(new DateTime(2028, 6, 1, 0, 0, 0, DateTimeKind.Utc));

        vm.Cards.Should().NotContain(c => c.Title.StartsWith("250th", StringComparison.Ordinal));
        vm.Cards.Should().HaveCount(9);
    }

    [Fact]
    public async Task QrzCards_EmptyLog_EveryCardAtZeroWithTheEmptyLogNote()
    {
        var vm = await Qrz(Now);

        vm.LogEmpty.Should().BeTrue();
        vm.Cards.Should().OnlyContain(c => c.Confirmed == 0 && c.Worked == 0);
        vm.QrzNote.Should().StartWith("Your log has no QRZ Logbook confirmations yet.");
    }

    private async Task<AwardsViewModel> Arrl(params LogContact[] contacts)
    {
        var history = History();
        await history.Refresh();
        var log = LogIndex.Build(contacts);
        var vm = new AwardsViewModel(() => log, ReferenceData.LoadCountries(), history, () => Now, a => a()) { SelectedMode = ModeGroups.AllModes };
        vm.Refresh();
        return vm;
    }

    [Fact]
    public async Task Refresh_Default_DxccSelectedWithCountriesStillNeeded()
    {
        var vm = await Arrl(new LogContact("JA1AAA", "20m", "FT8", "PM95", "JA", null, true, Now));

        vm.SelectedCardKey.Should().Be(AwardsViewModel.DxccKey);
        vm.Cards.Where(c => c.IsSelected).Select(c => c.Title).Should().Equal("DXCC");
        vm.IsCountryDetail.Should().BeTrue();
        vm.ShowScope.Should().BeTrue();
        vm.DetailTitle.Should().Be("Countries still needed");
    }

    [Fact]
    public async Task SelectCard_Was_ShowsThatAwardsStatesWithAFilter()
    {
        var vm = await Arrl(new LogContact("K1ABC", "20m", "FT8", "FN42", "K", "MA", true, Now),
            new LogContact("K6ABC", "20m", "FT8", "CM87", "K", "CA", false, Now));
        var was = vm.Cards.Single(c => c.Title == "WAS");

        vm.SelectCardCommand.Execute(was);

        was.IsSelected.Should().BeTrue();
        vm.Cards.Count(c => c.IsSelected).Should().Be(1);
        vm.IsCountryDetail.Should().BeFalse();
        vm.ShowScope.Should().BeFalse();
        vm.ShowHistory.Should().BeFalse();
        vm.DetailTitle.Should().Be("WAS");
        vm.DetailFilters.Should().Equal(AwardsViewModel.ShowNeeded, AwardsViewModel.ShowUnconfirmed, AwardsViewModel.ShowConfirmed, AwardsViewModel.ShowEverything);
        vm.SelectedDetailFilter.Should().Be(AwardsViewModel.ShowNeeded);
        vm.Needed.Should().HaveCount(48).And.NotContain(n => n.Name == "Massachusetts" || n.Name == "California");
        vm.NeededText.Should().Be("48 still needed · 1 worked, not confirmed · 1 confirmed");

        vm.SelectedDetailFilter = AwardsViewModel.ShowUnconfirmed;
        vm.Needed.Should().ContainSingle().Which.Should().Be(new NeededCountryViewModel("California", "worked, not confirmed", string.Empty, true));

        vm.SelectedDetailFilter = AwardsViewModel.ShowConfirmed;
        vm.Needed.Select(n => n.Name).Should().Equal("Massachusetts");

        vm.SelectedDetailFilter = AwardsViewModel.ShowEverything;
        vm.Needed.Should().HaveCount(50);
        vm.Needed[^1].Name.Should().Be("Massachusetts", "confirmed items come last");
    }

    [Fact]
    public async Task SelectCard_Vucc_HasNoStillNeededFilterAndOpensOnWhatItLists()
    {
        var vm = await Arrl(new LogContact("K1ABC", "6m", "FT8", "FN42", "K", "MA", true, Now));

        vm.SelectCardCommand.Execute(vm.Cards.Single(c => c.Title == "VUCC"));

        vm.DetailFilters.Should().Equal(AwardsViewModel.ShowUnconfirmed, AwardsViewModel.ShowConfirmed, AwardsViewModel.ShowEverything);
        vm.SelectedDetailFilter.Should().Be(AwardsViewModel.ShowConfirmed, "nothing waits on a confirmation, so it opens on what does");
        vm.Needed.Select(n => n.Name).Should().Equal("FN42");

        vm.SelectedDetailFilter = AwardsViewModel.ShowUnconfirmed;
        vm.Needed.Should().BeEmpty();
        vm.NeededText.Should().Be("0 worked, not confirmed · 1 confirmed · nothing to list here");
    }

    [Fact]
    public async Task SelectCard_Null_KeepsTheSelection()
    {
        var vm = await Arrl();
        vm.SelectCardCommand.Execute(vm.Cards[1]);

        vm.SelectCardCommand.Execute(null);

        vm.SelectedCardKey.Should().Be(vm.Cards[1].Key);
    }

    [Fact]
    public async Task Refresh_SelectedCardKept_AndFilterKept()
    {
        var vm = await Arrl(new LogContact("K1ABC", "20m", "FT8", "FN42", "K", "MA", true, Now));
        vm.SelectCardCommand.Execute(vm.Cards.Single(c => c.Title == "WAZ"));
        vm.SelectedDetailFilter = AwardsViewModel.ShowConfirmed;

        vm.Refresh();

        vm.DetailTitle.Should().Be("WAZ");
        vm.SelectedDetailFilter.Should().Be(AwardsViewModel.ShowConfirmed);
        vm.Cards.Single(c => c.IsSelected).Title.Should().Be("WAZ");
    }

    [Fact]
    public async Task SelectedProgram_Switch_SelectsTheFirstCardOfTheProgram()
    {
        var vm = await Arrl();
        vm.SelectCardCommand.Execute(vm.Cards.Single(c => c.Title == "WAS"));

        vm.SelectedProgram = AwardsViewModel.QrzProgram;

        vm.SelectedCardKey.Should().Be(AwardsViewModel.DxWorldKey);
        vm.Cards[0].IsSelected.Should().BeTrue();
        vm.IsCountryDetail.Should().BeTrue();
        vm.ShowScope.Should().BeFalse("DX World counts any band");
        vm.ShowHistory.Should().BeTrue();
        vm.DetailTitle.Should().Be("DX World Award: countries still needed");

        vm.SelectedProgram = AwardsViewModel.ArrlProgram;

        vm.SelectedCardKey.Should().Be(AwardsViewModel.DxccKey);
        vm.DetailTitle.Should().Be("Countries still needed");
    }

    [Fact]
    public async Task SelectCard_DxWorld_ListsTheQrzCountriesStillNeeded()
    {
        // LoTW-confirmed JA counts on QRZ; an eQSL-only confirmation does not, and DX World ignores the DXCC band choice.
        var vm = await Qrz(Now, new LogContact("JA1AAA", "20m", "FT8", "PM95", "JA", null, true, Now, LotwConfirmed: true),
            new LogContact("VK2AA", "20m", "FT8", "QF56", "VK", null, true, Now));
        vm.SelectedScope = vm.Scopes.Last();
        vm.IncludeUnconfirmed = true;

        vm.Needed.Should().NotContain(n => n.Name == "Japan");
        vm.Needed.Should().Contain(n => n.Name == "Australia" && n.Detail.EndsWith("worked, not confirmed"));
        vm.NeededText.Should().EndWith("on any band · 1 worked, not confirmed");
    }

    [Fact]
    public async Task SelectCard_ThirtyYears_ListsContactsWaitingOnQrz()
    {
        var vm = await Qrz(Now, new LogContact("JA1AAA", "20m", "FT8", null, "JA", null, true, Now, LotwConfirmed: true),
            new LogContact("VK2AA", "40m", "FT8", null, "VK", null, true, Now.AddDays(-1), QrzConfirmed: true));

        vm.SelectCardCommand.Execute(vm.Cards.Single(c => c.Title == "30 Years of QRZ"));

        vm.DetailFilters.Should().NotContain(AwardsViewModel.ShowNeeded);
        vm.Needed.Should().ContainSingle().Which.Should().Be(new NeededCountryViewModel("JA1AAA · 20 m · 12 Oct 2026", "not confirmed on QRZ", string.Empty, true));
        vm.NeededText.Should().Be("1 worked, not confirmed · 1 confirmed");

        vm.SelectedDetailFilter = AwardsViewModel.ShowEverything;
        vm.Needed.Select(n => n.Name).Should().Equal("JA1AAA · 20 m · 12 Oct 2026", "VK2AA · 40 m · 11 Oct 2026");
    }

    [Fact]
    public async Task SelectCard_Counties_ListsCountiesByName()
    {
        var vm = await Qrz(Now, new LogContact("K1ABC", "20m", "FT8", "FN42", "K", "MA", true, Now, QrzConfirmed: true, County: "MA,Middlesex"),
            new LogContact("K2ABC", "20m", "FT8", "FN31", "K", "NY", false, Now, County: "NY,Kings"));

        vm.SelectCardCommand.Execute(vm.Cards.Single(c => c.Title == "United States Counties Award"));
        vm.SelectedDetailFilter = AwardsViewModel.ShowEverything;

        vm.Needed.Select(n => (n.Name, n.Detail)).Should().Equal(("NY, Kings", "worked, not confirmed"), ("MA, Middlesex", "confirmed"));
    }

    [Fact]
    public async Task SelectCard_MasterOfRadio_NotWorkedWithWhenToLook_WorkedWithBands()
    {
        var vm = await Qrz(Now, new LogContact("JA1AAA", "20m", "FT8", null, "JA", null, true, Now, QrzConfirmed: true),
            new LogContact("JA1AAA", "40m", "FT8", null, "JA", null, false, Now));

        vm.SelectCardCommand.Execute(vm.Cards.Single(c => c.Title == "Master of Radio Communications"));

        vm.ShowHistory.Should().BeTrue();
        vm.Needed.Should().NotContain(n => n.Name == "Japan");
        vm.Needed.Should().Contain(n => n.Name == "Mongolia" && n.Detail == "Asia · not worked" && n.When == "Not heard in your decodes yet.");

        vm.SelectedDetailFilter = AwardsViewModel.ShowUnconfirmed;
        vm.Needed.Should().ContainSingle().Which.Should().Be(new NeededCountryViewModel("Japan", "Asia · 2 credits", "Confirmed on 20 m · Worked, not confirmed on 40 m", true));

        vm.SelectedDetailFilter = AwardsViewModel.ShowConfirmed;
        vm.Needed.Select(n => n.Name).Should().Equal("Japan");

        vm.SelectedDetailFilter = AwardsViewModel.ShowEverything;
        vm.Needed.Count(n => n.Name == "Japan").Should().Be(1, "a country with both kinds of credit is listed once");
        vm.NeededText.Should().Contain("1 worked, not confirmed · 1 confirmed");
    }

    [Fact]
    public async Task SelectCard_LongList_ListsTheFirst500AndSaysSo()
    {
        var contacts = Enumerable.Range(0, AwardsViewModel.MaxDetailRows + 20)
            .Select(i => new LogContact("K1ABC", "20m", "FT8", null, "K", null, false, Now, County: "TX,C" + i)).ToArray();
        var vm = await Qrz(Now, contacts);

        vm.SelectCardCommand.Execute(vm.Cards.Single(c => c.Title == "United States Counties Award"));

        vm.Needed.Should().HaveCount(AwardsViewModel.MaxDetailRows);
        vm.NeededText.Should().Be("520 worked, not confirmed · 0 confirmed · the first 500 are listed");
    }

    [Fact]
    public async Task SelectedDetailFilter_ClearedByTheComboBox_FallsBackToTheFirstChoice()
    {
        var vm = await Arrl();
        vm.SelectCardCommand.Execute(vm.Cards.Single(c => c.Title == "WAS"));
        vm.SelectedDetailFilter = AwardsViewModel.ShowConfirmed;

        vm.SelectedDetailFilter = null!;

        vm.SelectedDetailFilter.Should().Be(AwardsViewModel.ShowNeeded);
        vm.Needed.Should().HaveCount(50);
    }

    [Fact]
    public async Task SelectCard_OtherCard_RaisesTheFilterEvenWhenItIsTheSame()
    {
        var vm = await Arrl();
        vm.SelectCardCommand.Execute(vm.Cards.Single(c => c.Title == "WAS"));
        var raised = new List<string?>();
        vm.PropertyChanged += (_, e) => raised.Add(e.PropertyName);

        vm.SelectCardCommand.Execute(vm.Cards.Single(c => c.Title == "WAZ"));

        raised.Should().Contain(nameof(AwardsViewModel.SelectedDetailFilter), "the combo box must show its choice again");
        raised.Should().NotContain(nameof(AwardsViewModel.DetailFilters), "WAS and WAZ offer the same choices");
        vm.DetailTitle.Should().Be("WAZ");
    }

    [Fact]
    public async Task SelectCard_MasterOfRadioContinentReached_ItsCountriesAreNotStillNeeded()
    {
        var countries = ReferenceData.LoadCountries();
        var bands = new[] { "160m", "80m", "40m", "30m", "20m", "17m", "15m", "12m", "10m", "6m" };
        var contacts = countries.Entities.Where(e => e.Continent == "SA")
            .SelectMany(e => bands.Select(b => new LogContact("X1X", b, "FT8", null, e.Key, null, true, Now, QrzConfirmed: true)))
            .Take(30).ToArray();
        var vm = await Qrz(Now, contacts);

        vm.SelectCardCommand.Execute(vm.Cards.Single(c => c.Title == "Master of Radio Communications"));

        vm.Needed.Should().NotContain(n => n.Detail.StartsWith("South America", StringComparison.Ordinal));
        vm.Needed.Should().Contain(n => n.Detail == "Asia · not worked");
    }

    [Fact]
    public async Task SelectCard_EmptyLog_OpensOnTheFirstChoice()
    {
        var vm = await Arrl();

        vm.SelectCardCommand.Execute(vm.Cards.Single(c => c.Title == "VUCC"));

        vm.SelectedDetailFilter.Should().Be(AwardsViewModel.ShowUnconfirmed);
        vm.NeededText.Should().EndWith("nothing to list here");
    }
}
