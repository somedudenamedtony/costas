// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.
using Ft8Client.Data.Radios;

namespace Ft8Client.Data.Tests;

public class RadioNamesTests
{
    [Theory]
    [InlineData("IC-9700")]
    [InlineData("9700")]
    [InlineData("FT-991A 2 m")]
    [InlineData("vhf_shack.2")]
    [InlineData("A")]
    [InlineData("CONSOLE")]
    [InlineData("COM10")]
    [InlineData("IC.COM1")]
    public void Problem_AllowedName_None(string name) => RadioNames.Problem(name).Should().BeNull();

    [Theory]
    [InlineData(null, RadioNameProblem.Empty)]
    [InlineData("", RadioNameProblem.Empty)]
    [InlineData("   ", RadioNameProblem.Empty)]
    [InlineData(" 9700", RadioNameProblem.Edges)]
    [InlineData("9700 ", RadioNameProblem.Edges)]
    [InlineData(".9700", RadioNameProblem.Edges)]
    [InlineData("9700.", RadioNameProblem.Edges)]
    [InlineData("..", RadioNameProblem.Edges)]
    [InlineData("a/b", RadioNameProblem.Characters)]
    [InlineData("a\\b", RadioNameProblem.Characters)]
    [InlineData("a:b", RadioNameProblem.Characters)]
    [InlineData("IC*9700", RadioNameProblem.Characters)]
    [InlineData("Funkgerät", RadioNameProblem.Characters)]
    [InlineData("con", RadioNameProblem.Reserved)]
    [InlineData("COM3", RadioNameProblem.Reserved)]
    [InlineData("Lpt1", RadioNameProblem.Reserved)]
    [InlineData("COM1.9700", RadioNameProblem.Reserved)]
    [InlineData("nul.txt", RadioNameProblem.Reserved)]
    [InlineData("AUX .2", RadioNameProblem.Reserved)]
    [InlineData("COM0", RadioNameProblem.Reserved)]
    [InlineData("lpt0.a", RadioNameProblem.Reserved)]
    public void Problem_NameNotAllowed_SaysWhy(string? name, RadioNameProblem expected) => RadioNames.Problem(name).Should().Be(expected);

    [Fact]
    public void Problem_LongestAllowed_OkAndOneMoreTooLong()
    {
        RadioNames.Problem(new string('a', RadioNames.MaxLength)).Should().BeNull();
        RadioNames.Problem(new string('a', RadioNames.MaxLength + 1)).Should().Be(RadioNameProblem.TooLong);
    }
}
