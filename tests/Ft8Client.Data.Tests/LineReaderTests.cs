// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.

using System.Text;
using Ft8Client.Data.Wsjtx;

namespace Ft8Client.Data.Tests;

public class LineReaderTests
{
    private static List<(string Line, long Position)> All(string text)
    {
        var r = new LineReader(new MemoryStream(Encoding.UTF8.GetBytes(text)));
        var result = new List<(string, long)>();
        while (r.Next(out var line)) result.Add((Encoding.UTF8.GetString(line), r.Position));
        return result;
    }

    [Fact]
    public void Next_WholeLines_PositionAfterEach()
    {
        All("ab\ncde\n\nf").Should().Equal(("ab", 3L), ("cde", 7L), ("", 8L));
    }

    [Fact]
    public void Next_LinesAcrossBufferEdges_Whole()
    {
        var line = new string('x', 70_000);
        var text = line[..100] + "\n" + line[..65_530] + "\n" + "end\n";
        var lines = All(text);
        lines.Select(l => l.Line.Length).Should().Equal(100, LineReader.MaxLine, 3);
        lines[^1].Position.Should().Be(Encoding.UTF8.GetByteCount(text));
    }

    [Fact]
    public void Next_StartsMidStream_PositionCountsFromThere()
    {
        var stream = new MemoryStream("skip\nkeep\n"u8.ToArray()) { Position = 5 };
        var r = new LineReader(stream);
        r.Next(out var line).Should().BeTrue();
        Encoding.UTF8.GetString(line).Should().Be("keep");
        r.Position.Should().Be(10);
        r.LinesSinceMark.Should().Be(1);
        r.Mark();
        r.LinesSinceMark.Should().Be(0);
        r.Next(out _).Should().BeFalse();
    }

    [Fact]
    public void Next_Empty_False() => All(string.Empty).Should().BeEmpty();
}
