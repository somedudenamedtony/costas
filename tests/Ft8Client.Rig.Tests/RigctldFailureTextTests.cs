// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.

using Ft8Client.Core.Processes;
using Ft8Client.Core.Radio;
using Ft8Client.Core.Time;
using Ft8Client.Rig;
using Ft8Client.Tests.Shared;

namespace Ft8Client.Rig.Tests;

/// <summary>
/// The error a failed rigctld start reports keeps rigctld's own words, so the app can name the cause. The stand-in
/// prints what Hamlib 4.6.5's rigctld prints on its error output (tests/rigctld.c) and exits.
/// </summary>
public class RigctldFailureTextTests
{
    [Theory]
    [InlineData("rig_open: error = IO error /dev/ttyCostasNoSuchPort No such file or directory", RadioProblem.PortMissing)]
    [InlineData("rig_open: error = IO error /dev/ttyUSB0 Permission denied", RadioProblem.PortPermission)]
    [InlineData("Config parameter error: Invalid configuration", RadioProblem.BadSetting)]
    [InlineData("Unknown rig num 9999, or initialization error.", RadioProblem.UnknownModel)]
    public async Task Start_RigctldExitsWithHamlibError_ErrorNamesTheCause(string hamlibSays, RadioProblem expected)
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "The stand-in rigctld is a shell script.");
        var dir = Directory.CreateTempSubdirectory("costas-rigctld-").FullName;
        try
        {
            var exe = Path.Combine(dir, "rigctld");
            ExecutableScript.Write(exe, $"#!/bin/sh\necho '{hamlibSays}' >&2\nexit 1\n");

            var act = () => RigctldRig.StartAsync(new RigctldOptions(exe, 1049, "/dev/ttyUSB0", 38400), NullProcessGuard.Instance, SystemClock.Instance,
                TestContext.Current.CancellationToken);

            var error = (await act.Should().ThrowAsync<RigException>()).Which.Message;
            error.Should().Contain(hamlibSays);
            RadioProblemAdvice.Classify(error, networkModel: false, portListed: null, windows: false).Should().Be(expected);
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }
}
