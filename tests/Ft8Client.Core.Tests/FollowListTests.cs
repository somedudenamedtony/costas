// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.

using Ft8Client.Core.Ranking;

namespace Ft8Client.Core.Tests;

public class FollowListTests
{
    [Fact]
    public void Add_NewCalls_ListedInOrderFollowed()
    {
        var f = new FollowList();
        f.Add("zl2rpa").Should().BeTrue();
        f.Add("EA8XX").Should().BeTrue();
        f.Calls.Should().Equal("ZL2RPA", "EA8XX");
        f.Count.Should().Be(2);
    }

    [Fact]
    public void Add_CallAlreadyFollowed_KeepsItsPlaceAndIsNotListedTwice()
    {
        var f = new FollowList();
        f.Add("ZL2RPA");
        f.Add("EA8XX");
        f.Add(" zl2rpa ").Should().BeTrue();
        f.Calls.Should().Equal("ZL2RPA", "EA8XX");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("<...>")]
    [InlineData("<K1ABC>")]
    public void Add_EmptyOrUnresolvedCall_Refused(string? call)
    {
        var f = new FollowList();
        f.Add(call).Should().BeFalse();
        f.Count.Should().Be(0);
    }

    [Fact]
    public void Add_ListFull_RefusedAndNothingDropped()
    {
        var f = new FollowList();
        for (var i = 0; i < FollowList.Max; i++) f.Add($"K{i}ABC").Should().BeTrue();
        f.IsFull.Should().BeTrue();

        f.Add("ZL2RPA").Should().BeFalse();
        f.Calls.Should().HaveCount(FollowList.Max).And.NotContain("ZL2RPA").And.StartWith("K0ABC");
    }

    [Fact]
    public void Add_ListFullAndCallAlreadyFollowed_StillTrue()
    {
        var f = new FollowList();
        for (var i = 0; i < FollowList.Max; i++) f.Add($"K{i}ABC");
        f.Add("k3abc").Should().BeTrue();
        f.Count.Should().Be(FollowList.Max);
    }

    [Fact]
    public void Remove_FollowedCall_GoneAndOthersKeepTheirOrder()
    {
        var f = new FollowList();
        f.Add("A1AA");
        f.Add("B2BB");
        f.Add("C3CC");
        f.Remove("b2bb").Should().BeTrue();
        f.Calls.Should().Equal("A1AA", "C3CC");
        f.Contains("B2BB").Should().BeFalse();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("ZL2RPA")]
    public void Remove_NotFollowed_False(string? call)
    {
        var f = new FollowList();
        f.Add("EA8XX");
        f.Remove(call).Should().BeFalse();
        f.Calls.Should().Equal("EA8XX");
    }

    [Fact]
    public void Remove_FullList_MakesRoomForAnother()
    {
        var f = new FollowList();
        for (var i = 0; i < FollowList.Max; i++) f.Add($"K{i}ABC");
        f.Remove("K0ABC");
        f.Add("ZL2RPA").Should().BeTrue();
        f.Calls[^1].Should().Be("ZL2RPA");
    }

    [Fact]
    public void RemoveWhere_MatchingCalls_Unfollowed()
    {
        var f = new FollowList();
        f.Add("ZL2RPA");
        f.Add("EA8XX");
        f.RemoveWhere(c => c.StartsWith("ZL", StringComparison.Ordinal));
        f.Calls.Should().Equal("EA8XX");
    }

    [Fact]
    public void RemoveWhere_NullMatch_Throws()
    {
        var act = () => new FollowList().RemoveWhere(null!);
        act.Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public void Clear_Followed_Empty()
    {
        var f = new FollowList();
        f.Add("ZL2RPA");
        f.Clear();
        f.Count.Should().Be(0);
        f.Contains("ZL2RPA").Should().BeFalse();
        f.Contains(null).Should().BeFalse();
    }
}
