// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.

using Ft8Client.Core.Radio;

namespace Ft8Client.Core.Tests.Radio;

public class RadioProblemAdviceTests
{
    // The error texts are the shapes RigctldRig builds: "rigctld stopped: <rigctld's error output>" when rigctld exits,
    // "rigctld is not answering: <first read's error> (<error output>)" when it keeps running, and its own start errors.
    [Theory]
    [InlineData("rigctld stopped: rig_open: error = IO error COM3 No such file or directory", true, RadioProblem.PortMissing)]
    [InlineData("rigctld is not answering: Could not read the frequency (RPRT -6). (rig_open: error = IO error COM3 Permission denied)", true, RadioProblem.PortBusy)]
    [InlineData("rigctld is not answering: Could not read the frequency (RPRT -6). (rig_open: error = IO error /dev/ttyUSB0 Permission denied)", false, RadioProblem.PortPermission)]
    [InlineData("rigctld stopped: rig_open: error = Access denied COM3", true, RadioProblem.PortBusy)]
    [InlineData("rigctld stopped: rig_open: error = Access denied /dev/ttyUSB0", false, RadioProblem.PortPermission)]
    [InlineData("rigctld is not answering: Could not read the frequency (RPRT -6).", true, RadioProblem.PortBusy)]
    [InlineData("rigctld stopped: rig_open: error = IO error COM3 Result too large", true, RadioProblem.PortBusy)]
    [InlineData("rigctld is not answering: Could not read the frequency (RPRT -5).", true, RadioProblem.NoAnswer)]
    [InlineData("rigctld is not answering: rigctld did not answer in time.", true, RadioProblem.NoAnswer)]
    [InlineData("rigctld stopped: rig_open: error = Communication timed out COM3 No error", true, RadioProblem.NoAnswer)]
    [InlineData("rigctld is not answering: Could not read the frequency (RPRT -20).", true, RadioProblem.PoweredOff)]
    [InlineData("rigctld stopped: rig_open: error = Rig is not powered on COM3", true, RadioProblem.PoweredOff)]
    [InlineData("rigctld stopped: Config parameter error: Invalid configuration", true, RadioProblem.BadSetting)]
    [InlineData("rigctld is not answering: Could not read the frequency (RPRT -2).", true, RadioProblem.BadSetting)]
    [InlineData("rigctld stopped: Unknown rig num 9999, or initialization error. Please check with --list option.", true, RadioProblem.UnknownModel)]
    [InlineData("rigctld could not be started: Access is denied.", true, RadioProblem.HamlibWontStart)]
    [InlineData("rigctld did not start.", false, RadioProblem.HamlibWontStart)]
    [InlineData("The radio did something new", true, RadioProblem.Unknown)]
    [InlineData("", true, RadioProblem.Unknown)]
    public void Classify_SerialRadioError_NamesTheCause(string error, bool windows, RadioProblem expected)
    {
        RadioProblemAdvice.Classify(error, networkModel: false, portListed: true, windows).Should().Be(expected);
    }

    [Fact]
    public void Classify_NullError_Unknown()
    {
        RadioProblemAdvice.Classify(null, networkModel: false, portListed: null, windows: true).Should().Be(RadioProblem.Unknown);
    }

    [Theory]
    [InlineData("rigctld is not answering: Could not read the frequency (RPRT -5).")]
    [InlineData("rigctld is not answering: Could not read the frequency (RPRT -6).")]
    [InlineData("The radio did something new")]
    public void Classify_PortNotListed_PortMissingWhateverTheText(string error)
    {
        RadioProblemAdvice.Classify(error, networkModel: false, portListed: false, windows: true).Should().Be(RadioProblem.PortMissing);
    }

    [Fact]
    public void Classify_PortListedUnknown_GoesByTheText()
    {
        RadioProblemAdvice.Classify("rigctld is not answering: rigctld did not answer in time.", false, portListed: null, windows: true)
            .Should().Be(RadioProblem.NoAnswer);
    }

    [Theory]
    [InlineData("rigctld is not answering: rigctld connection failed: Connection refused")]
    [InlineData("rigctld is not answering: rigctld did not answer in time.")]
    [InlineData("rigctld is not answering: Could not read the frequency (RPRT -6). (rig_open: error = IO error 127.0.0.1:12345 Connection refused)")]
    [InlineData("rigctld stopped: Подключение не установлено")]
    public void Classify_NetworkModel_ProgramNotAnswering(string error)
    {
        RadioProblemAdvice.Classify(error, networkModel: true, portListed: null, windows: true).Should().Be(RadioProblem.NetworkNotAnswering);
    }

    [Theory]
    [InlineData("rigctld stopped: Config parameter error: Invalid configuration", RadioProblem.BadSetting)]
    [InlineData("rigctld could not be started: The system cannot find the file specified.", RadioProblem.HamlibWontStart)]
    [InlineData("rigctld stopped: Unknown rig num 9999, or initialization error.", RadioProblem.UnknownModel)]
    public void Classify_NetworkModelLocalProblem_NamesTheLocalCause(string error, RadioProblem expected)
    {
        RadioProblemAdvice.Classify(error, networkModel: true, portListed: null, windows: true).Should().Be(expected);
    }

    [Fact]
    public void NextStep_EveryKnownProblem_HasText()
    {
        foreach (var p in Enum.GetValues<RadioProblem>().Where(p => p != RadioProblem.Unknown))
            RadioProblemAdvice.NextStep(p, "COM3").Should().NotBeNullOrWhiteSpace(p.ToString());
    }

    [Fact]
    public void NextStep_Unknown_Null()
    {
        RadioProblemAdvice.NextStep(RadioProblem.Unknown, "COM3").Should().BeNull();
    }

    [Theory]
    [InlineData(RadioProblem.PortMissing)]
    [InlineData(RadioProblem.PortBusy)]
    [InlineData(RadioProblem.PortPermission)]
    public void NextStep_PortProblem_NamesThePort(RadioProblem problem)
    {
        RadioProblemAdvice.NextStep(problem, " COM7 ").Should().Contain("COM7").And.NotContain(" COM7 ");
        RadioProblemAdvice.NextStep(problem, null).Should().Contain("the radio's port");
        RadioProblemAdvice.NextStep(problem, "  ").Should().Contain("the radio's port");
    }

    [Fact]
    public void NextStep_PortBusy_SaysCostasKeepsTrying()
    {
        RadioProblemAdvice.NextStep(RadioProblem.PortBusy, "COM3").Should().Contain("WSJT-X").And.Contain("keeps trying");
    }

    [Fact]
    public void NextStep_PortPermission_NamesTheDialoutGroup()
    {
        RadioProblemAdvice.NextStep(RadioProblem.PortPermission, "/dev/ttyUSB0").Should().Contain("dialout");
    }

    [Fact]
    public void Describe_KnownProblem_StepFirstThenTheError()
    {
        const string error = "rigctld is not answering: Could not read the frequency (RPRT -5).";

        var text = RadioProblemAdvice.Describe(RadioProblem.NoAnswer, error, "COM3");

        text.Should().StartWith("The radio did not answer. Check that the radio is on").And.EndWith("Details: " + error);
    }

    [Fact]
    public void Describe_UnknownProblem_TheErrorAlone()
    {
        RadioProblemAdvice.Describe(RadioProblem.Unknown, " rigctld exited. ", "COM3").Should().Be("rigctld exited.");
    }

    [Fact]
    public void Describe_KnownProblemNoError_TheStepAlone()
    {
        RadioProblemAdvice.Describe(RadioProblem.PoweredOff, null, null)
            .Should().Be(RadioProblemAdvice.NextStep(RadioProblem.PoweredOff, null));
    }

    [Fact]
    public void UsageName_EveryProblem_FixedDistinctSnakeCase()
    {
        var names = Enum.GetValues<RadioProblem>().Select(RadioProblemAdvice.UsageName).ToList();

        names.Should().OnlyHaveUniqueItems();
        names.Should().AllSatisfy(n => n.Should().MatchRegex("^[a-z_]+$"));
        RadioProblemAdvice.UsageName(RadioProblem.Unknown).Should().Be("unknown");
        RadioProblemAdvice.UsageName(RadioProblem.PortBusy).Should().Be("port_busy");
    }
}
