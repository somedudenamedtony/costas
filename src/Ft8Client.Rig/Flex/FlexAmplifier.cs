// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.

namespace Ft8Client.Rig.Flex;

/// <summary>An amplifier paired with the radio, such as a 4O3A PowerGenius XL, as last reported.</summary>
/// <param name="Handle">The radio's handle for it, <c>0x18E5F0AA</c>; commands name it.</param>
/// <param name="Model">The model it registered with, <c>PowerGeniusXL</c>.</param>
/// <param name="State">Its state.</param>
/// <param name="BeforeFault">
/// While <paramref name="State"/> is <see cref="FlexAmpState.Fault"/>, the last state reported before the fault
/// (standby, idle or transmitting); <see cref="FlexAmpState.Unknown"/> when there was none, or when not in fault.
/// </param>
public sealed record FlexAmplifier(string Handle, string Model, FlexAmpState State, FlexAmpState BeforeFault = FlexAmpState.Unknown)
{
    /// <summary>
    /// Whether the amplifier is in operate (amplifying when the radio transmits) or standby: true for idle and
    /// transmitting, false for standby, null while starting or unknown. FAULT says nothing about the switch: a
    /// PowerGenius XL reports STANDBY and then FAULT the moment it comes online while it stays in standby (FLEX-8600,
    /// Costas 0.1.1020), so in fault this is the state before the fault, and null when there was none.
    /// </summary>
    public bool? InOperate => (State == FlexAmpState.Fault ? BeforeFault : State) switch
    {
        FlexAmpState.Standby => false,
        FlexAmpState.Idle or FlexAmpState.TransmitA or FlexAmpState.TransmitB => true,
        _ => null,
    };

    /// <summary>True when <see cref="InOperate"/> is known to be true.</summary>
    public bool Operate => InOperate == true;

    /// <summary>True while the amplifier reports a fault.</summary>
    public bool Fault => State == FlexAmpState.Fault;

    /// <summary>True while the amplifier says it is transmitting.</summary>
    public bool Transmitting => State is FlexAmpState.TransmitA or FlexAmpState.TransmitB;

    /// <summary>True while it is powering up, checking itself, or has reported no state Costas knows.</summary>
    public bool Starting => State is FlexAmpState.Unknown or FlexAmpState.PowerUp or FlexAmpState.SelfCheck;

    /// <summary>The model for display, <c>PowerGenius XL</c>.</summary>
    public string Name => FlexModelNames.Display(Model, "Amplifier");
}
