// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.

namespace Ft8Client.Data.Wsjtx;

/// <summary>
/// Reads whole lines from a stream as bytes, keeping the byte offset after the last whole line, so a reader can save
/// exactly where it stopped. A last line with no line end is not returned.
/// </summary>
internal sealed class LineReader(Stream stream)
{
    /// <summary>The longest line kept; anything longer is cut there (no WSJT-X line comes close).</summary>
    public const int MaxLine = 4096;

    private readonly byte[] _buffer = new byte[1 << 16];
    private readonly byte[] _line = new byte[MaxLine];
    private int _start;
    private int _end;
    private bool _eof;

    /// <summary>The stream offset just after the last line returned.</summary>
    public long Position { get; private set; } = stream.Position;

    /// <summary>Lines returned since <see cref="Mark"/>.</summary>
    public int LinesSinceMark { get; private set; }

    /// <summary>Starts counting <see cref="LinesSinceMark"/> again.</summary>
    public void Mark() => LinesSinceMark = 0;

    /// <summary>The next whole line without its line end, or false at the end of the stream.</summary>
    public bool Next(out ReadOnlySpan<byte> line)
    {
        var length = 0;
        var consumed = 0L;
        while (true)
        {
            if (_start == _end)
            {
                if (_eof) break;
                _start = 0;
                _end = stream.Read(_buffer, 0, _buffer.Length);
                if (_end == 0)
                {
                    _eof = true;
                    break;
                }
            }
            var span = _buffer.AsSpan(_start, _end - _start);
            var nl = span.IndexOf((byte)'\n');
            var take = nl < 0 ? span.Length : nl;
            var copy = Math.Min(take, MaxLine - length);
            span[..copy].CopyTo(_line.AsSpan(length));
            length += copy;
            consumed += take;
            if (nl >= 0)
            {
                _start += nl + 1;
                Position += consumed + 1;
                LinesSinceMark++;
                line = _line.AsSpan(0, length);
                return true;
            }
            _start = _end;
        }
        line = default;
        return false;
    }
}
