// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.

using Ft8Client.Data.Wsjtx;

namespace Ft8Client.Data.Tests;

public class QtIniFileTests
{
    [Theory]
    [InlineData("K1ABC", "K1ABC")]
    [InlineData("  K1ABC  ", "K1ABC")]
    [InlineData("\"  spaced  \"", "  spaced  ")]
    [InlineData("\"Microphone (USB Audio, CODEC)\"", "Microphone (USB Audio, CODEC)")]
    [InlineData("a, b,c", "a, b, c")]
    [InlineData(@"C:\\Users\\op", @"C:\Users\op")]
    [InlineData(@"tab\there", "tab\there")]
    [InlineData(@"\x64\x65\x66\x61ult", "default")]
    [InlineData(@"\x12\x64\x65\x66\x61ult_data_bits\0", "\u0012default_data_bits\0")]
    [InlineData(@"\xe9t\xe9", "été")]
    [InlineData(@"\x263a", "\u263a")]
    [InlineData(@"\101\0\x41", "A\0A")]
    [InlineData(@"say \""hi\""", "say \"hi\"")]
    [InlineData("", "")]
    public void UnescapeValue_QtEscapes_ReadAsQtDoes(string stored, string expected) =>
        QtIniFile.UnescapeValue(stored).Should().Be(expected);

    [Theory]
    [InlineData("MyCall", "MyCall")]
    [InlineData(@"Portable\Configuration\MyCall", "Portable/Configuration/MyCall")]
    [InlineData(@"My%20Rig\Configuration\MyCall", "My Rig/Configuration/MyCall")]
    [InlineData("%U00e9t%U00e9", "été")]
    [InlineData("100%", "100%")]
    [InlineData("%zz", "%zz")]
    public void UnescapeKey_QtKeyEscapes_ReadAsQtDoes(string stored, string expected) =>
        QtIniFile.UnescapeKey(stored).Should().Be(expected);

    [Fact]
    public void Parse_SectionsCommentsAndGeneral_KeysHaveGroupPaths()
    {
        var ini = QtIniFile.Parse("""
            [General]
            RxFreq_old=1500
            ; a comment
            # another
            not a key line

            [Configuration]
            MyCall=K1ABC
            window\geometry=@ByteArray(\x1)
            [MultiSettings]
            CurrentName=Default
            Portable\Configuration\MyCall=K1ABC/P
            [broken
            """);

        ini.Get("RxFreq_old").Should().Be("1500");
        ini.Get("Configuration/MyCall").Should().Be("K1ABC");
        ini.Get("Configuration/window/geometry").Should().Be("@ByteArray(\u0001)");
        ini.Get("MultiSettings/CurrentName").Should().Be("Default");
        ini.Get("MultiSettings/Portable/Configuration/MyCall").Should().Be("K1ABC/P");
        ini.Get("Configuration/Missing").Should().BeNull();
        ini.Keys.Should().HaveCount(5);
    }

    [Fact]
    public void Parse_WindowsLineEndsAndByteOrderMark_Read()
    {
        var bytes = new byte[] { 0xEF, 0xBB, 0xBF }.Concat("[Configuration]\r\nMyCall=K1ABC\r\nMyGrid=FN42\r\n"u8.ToArray()).ToArray();
        var ini = QtIniFile.Parse(QtIniFile.Decode(bytes));
        ini.Get("Configuration/MyCall").Should().Be("K1ABC");
        ini.Get("Configuration/MyGrid").Should().Be("FN42");
    }

    [Fact]
    public void Decode_NotUtf8_ReadAsLatin1()
    {
        QtIniFile.Decode([0x41, 0xE9, 0x42]).Should().Be("AéB");
    }

    [Fact]
    public void Parse_EmptyKey_Ignored()
    {
        QtIniFile.Parse("=value\n").Keys.Should().BeEmpty();
    }
}
