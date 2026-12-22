// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.

namespace Ft8Client.Core.Radio;

/// <summary>
/// Why Costas could not connect to the radio through Hamlib, as far as the error text and the computer's port list can
/// tell. Each kind has one next step for the operator (<see cref="RadioProblemAdvice"/>) and a fixed name for usage
/// statistics (<see cref="RadioProblemAdvice.UsageName"/>).
/// </summary>
public enum RadioProblem
{
    /// <summary>The error does not match any known cause.</summary>
    Unknown,

    /// <summary>The radio's serial port is not on this computer now: unplugged, switched off, or a different number.</summary>
    PortMissing,

    /// <summary>The port is there but could not be opened. On Windows that means another program has it open.</summary>
    PortBusy,

    /// <summary>The port could not be opened for lack of permission (Linux: the user is not in the dialout group).</summary>
    PortPermission,

    /// <summary>The port opened but the radio did not answer: switched off, wrong model, baud rate or CI-V address.</summary>
    NoAnswer,

    /// <summary>Hamlib reported that the radio is switched off.</summary>
    PoweredOff,

    /// <summary>Hamlib refused a setting from the Hamlib settings box (<c>rigctld -C</c>).</summary>
    BadSetting,

    /// <summary>This Hamlib does not know the chosen radio model.</summary>
    UnknownModel,

    /// <summary>rigctld could not be started at all (missing, blocked by security software, or the wrong build).</summary>
    HamlibWontStart,

    /// <summary>A network radio or program (FLRig, another rigctld, SmartSDR and similar) did not answer at its address.</summary>
    NetworkNotAnswering,
}
