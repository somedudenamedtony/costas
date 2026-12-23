// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.

using FluentAssertions;
using Ft8Client.Audio.Backends;
using Xunit;

namespace Ft8Client.App.Tests;

public class MacMicrophoneProblemTests
{
    [Fact]
    public void MicrophoneProblem_Denied_SaysWhereToTurnCostasOn()
    {
        AppHost.MicrophoneProblem(MicrophoneAccess.Denied).Should()
            .Contain("Privacy & Security › Microphone").And.Contain("turn Costas on").And.Contain("reopen Costas");
    }

    [Fact]
    public void MicrophoneProblem_Restricted_SaysTheMacIsManaged()
    {
        AppHost.MicrophoneProblem(MicrophoneAccess.Restricted).Should().Contain("managed");
    }

    [Theory]
    [InlineData(MicrophoneAccess.Authorized)]
    [InlineData(MicrophoneAccess.NotDetermined)]
    [InlineData(MicrophoneAccess.Unknown)]
    public void MicrophoneProblem_AllowedOrNotYetAsked_IsNoProblem(MicrophoneAccess access)
    {
        // Not asked yet: macOS asks when the input opens. Unknown: the input is opened rather than refused on a guess.
        AppHost.MicrophoneProblem(access).Should().BeNull();
    }
}
