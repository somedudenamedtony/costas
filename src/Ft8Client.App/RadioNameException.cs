// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.
using Ft8Client.Data.Radios;

namespace Ft8Client.App;

/// <summary>Thrown at start when <c>--radio</c> names a radio with a name that is not allowed (a hand-made shortcut).</summary>
public sealed class RadioNameException(string name, RadioNameProblem problem)
    : Exception(Describe(name, problem))
{
    private static string Describe(string name, RadioNameProblem problem) =>
        $"--radio \"{name}\" cannot name a radio ({problem}). Use letters, digits, spaces, '-', '_' and '.', at most {RadioNames.MaxLength} characters.";
}
