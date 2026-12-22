// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.
using Ft8Client.Core.Localization;

namespace Ft8Client.Core.Radio;

/// <summary>
/// Turns a failed radio connection into a <see cref="RadioProblem"/> and one next step for the operator. The error text
/// is what Costas's rigctld host reported: Hamlib's own words from rigctld's error output ("rig_open: error = IO error
/// COM3 …", "Config parameter error: …"), an RPRT code from the first frequency read, or Costas's own wording ("rigctld
/// did not answer in time", "rigctld could not be started"). Hamlib's wording is from its 4.6.5 source
/// (<c>rigerror_table</c> in src/rig.c, tests/rigctld.c); see docs/08-open-questions.md.
/// </summary>
public static class RadioProblemAdvice
{
    /// <summary>
    /// The likely cause of a failed connection.
    /// </summary>
    /// <param name="error">The connection error text.</param>
    /// <param name="networkModel">True for a Hamlib model reached over the network (FLRig, NET rigctl, FlexRadio).</param>
    /// <param name="portListed">
    /// Whether the radio's serial port is in the computer's port list now, or null when that is not known (no serial port,
    /// or a port name the list does not hold, such as a Linux symlink).
    /// </param>
    /// <param name="windows">True on Windows, where a port that cannot be opened is held by another program.</param>
    public static RadioProblem Classify(string? error, bool networkModel, bool? portListed, bool windows)
    {
        var e = error ?? string.Empty;
        bool Has(string s) => e.Contains(s, StringComparison.OrdinalIgnoreCase);

        if (Has("could not be started") || Has("rigctld did not start")) return RadioProblem.HamlibWontStart;
        if (Has("Unknown rig num")) return RadioProblem.UnknownModel;
        if (Has("Config parameter error") || Has("Invalid configuration") || Has("RPRT -2)")) return RadioProblem.BadSetting;
        // Over the network the radio's own state is behind another program: whatever went wrong, that program did not
        // answer as the radio, and starting it or fixing its address is the next step.
        if (networkModel) return RadioProblem.NetworkNotAnswering;
        if (portListed == false || Has("No such file or directory") || Has("cannot find the file") || Has("does not exist"))
            return RadioProblem.PortMissing;
        if (Has("Permission denied") || Has("Access denied") || Has("Access is denied"))
            return windows ? RadioProblem.PortBusy : RadioProblem.PortPermission;
        if (Has("IO error") || Has("RPRT -6)")) return RadioProblem.PortBusy;
        if (Has("not powered on") || Has("RPRT -20)")) return RadioProblem.PoweredOff;
        if (Has("timed out") || Has("did not answer in time") || Has("RPRT -5)") || Has("is not answering")) return RadioProblem.NoAnswer;
        return RadioProblem.Unknown;
    }

    /// <summary>The next step for <paramref name="problem"/>, or null for <see cref="RadioProblem.Unknown"/>.</summary>
    /// <param name="problem">The cause.</param>
    /// <param name="port">The radio's serial port, such as COM3, or null.</param>
    public static string? NextStep(RadioProblem problem, string? port)
    {
        var p = string.IsNullOrWhiteSpace(port) ? Loc.T("the radio's port") : port.Trim();
        return problem switch
        {
            RadioProblem.PortMissing => Loc.F("{0} is not on this computer now. Check the radio's USB cable and that it is switched on, then choose the port again.", p),
            RadioProblem.PortBusy => Loc.F("Costas could not open {0}. Another program may have it open: close WSJT-X, JTDX, Flrig, OmniRig or the radio's own software. Costas keeps trying.", p),
            RadioProblem.PortPermission => Loc.F("Costas is not allowed to open {0}. Add your user to the dialout group (sudo usermod -aG dialout $USER), then log out and back in.", p),
            RadioProblem.NoAnswer => Loc.T("The radio did not answer.") + " " +
                Loc.T("Check that the radio is on, the model is right, and the radio's CAT (CI-V) baud rate matches. On Icom radios also check the CI-V address and that CI-V USB Echo Back is off."),
            RadioProblem.PoweredOff => Loc.T("The radio reports that it is switched off. Switch it on; Costas reconnects by itself."),
            RadioProblem.BadSetting => Loc.T("Hamlib refused a setting in the Hamlib settings box. Open Station setup, correct or clear it, and test again."),
            RadioProblem.UnknownModel => Loc.T("This Hamlib does not know the chosen radio model. Open Station setup and choose the radio again."),
            RadioProblem.HamlibWontStart => Loc.T("rigctld (Hamlib) could not be started. Reinstall Costas, and check that security software is not blocking it."),
            RadioProblem.NetworkNotAnswering => Loc.T("Nothing answered at the radio's network address. Start the program that controls the radio (Flrig, SmartSDR or the other rigctld), then check the address and port in Station setup."),
            _ => null,
        };
    }

    /// <summary>
    /// The status line: the next step first, so it shows in a narrow banner, then the original error as detail. The error
    /// alone when the cause is not known.
    /// </summary>
    public static string Describe(RadioProblem problem, string? error, string? port)
    {
        var detail = (error ?? string.Empty).Trim();
        if (NextStep(problem, port) is not { } step) return detail;
        return detail.Length == 0 ? step : Loc.F("{0} Details: {1}", step, detail);
    }

    /// <summary>The fixed name sent with usage statistics, such as "port_busy". Never holds the port or the error text.</summary>
    public static string UsageName(RadioProblem problem) => problem switch
    {
        RadioProblem.PortMissing => "port_missing",
        RadioProblem.PortBusy => "port_busy",
        RadioProblem.PortPermission => "port_permission",
        RadioProblem.NoAnswer => "no_answer",
        RadioProblem.PoweredOff => "powered_off",
        RadioProblem.BadSetting => "bad_setting",
        RadioProblem.UnknownModel => "unknown_model",
        RadioProblem.HamlibWontStart => "hamlib_wont_start",
        RadioProblem.NetworkNotAnswering => "network_not_answering",
        _ => "unknown",
    };
}
