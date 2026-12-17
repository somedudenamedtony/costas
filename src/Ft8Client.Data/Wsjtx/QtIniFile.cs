// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.

using System.Globalization;
using System.Text;

namespace Ft8Client.Data.Wsjtx;

/// <summary>
/// Reads a settings file written by Qt's <c>QSettings</c> in INI format, as WSJT-X writes its <c>WSJT-X.ini</c>. Keys
/// are full paths with <c>/</c> between groups (<c>Configuration/MyCall</c>, <c>MultiSettings/Portable/Configuration/MyCall</c>);
/// keys in <c>[General]</c> have no group. Values are unescaped as Qt does (quotes, <c>\x</c> hex and octal escapes,
/// <c>%XX</c> in keys) but not converted: an <c>@Variant(…)</c> value is returned as its unescaped text.
/// </summary>
public sealed class QtIniFile
{
    private readonly Dictionary<string, string> _values;

    private QtIniFile(Dictionary<string, string> values) => _values = values;

    /// <summary>Every key, in no particular order.</summary>
    public IEnumerable<string> Keys => _values.Keys;

    /// <summary>The value of <paramref name="key"/> (case-sensitive, as Qt on Linux and as WSJT-X writes it), or null.</summary>
    public string? Get(string key) => _values.GetValueOrDefault(key);

    /// <summary>Reads a file. I/O errors propagate.</summary>
    public static QtIniFile Load(string path) => Parse(Decode(File.ReadAllBytes(path)));

    /// <summary>
    /// The text of an INI file's bytes. Qt 5 escapes everything outside ASCII, Qt 6 writes UTF-8; anything that is not
    /// valid UTF-8 is read as Latin-1 so a stray byte cannot stop the rest being read.
    /// </summary>
    public static string Decode(byte[] bytes)
    {
        ArgumentNullException.ThrowIfNull(bytes);
        var start = bytes is [0xEF, 0xBB, 0xBF, ..] ? 3 : 0;
        try
        {
            return new UTF8Encoding(false, true).GetString(bytes, start, bytes.Length - start);
        }
        catch (DecoderFallbackException)
        {
            return Encoding.Latin1.GetString(bytes);
        }
    }

    /// <summary>Parses INI text. Lines that are not a section, a key or a continuation are ignored.</summary>
    public static QtIniFile Parse(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        var section = string.Empty;
        var lines = text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n').Split('\n');
        for (var i = 0; i < lines.Length; i++)
        {
            var line = lines[i];
            // A backslash at the end of a line carries the value on to the next line.
            while (line.EndsWith('\\') && !line.EndsWith("\\\\", StringComparison.Ordinal) && i + 1 < lines.Length) line = line[..^1] + lines[++i];
            var trimmed = line.TrimStart();
            if (trimmed.Length == 0 || trimmed[0] is ';' or '#') continue;
            if (trimmed[0] == '[')
            {
                var end = trimmed.IndexOf(']', StringComparison.Ordinal);
                if (end < 0) continue;
                var name = UnescapeKey(trimmed[1..end].Trim());
                section = name.Equals("General", StringComparison.OrdinalIgnoreCase) ? string.Empty : name;
                continue;
            }
            var eq = trimmed.IndexOf('=', StringComparison.Ordinal);
            if (eq <= 0) continue;
            var key = UnescapeKey(trimmed[..eq].Trim());
            if (key.Length == 0) continue;
            var full = section.Length == 0 ? key : section + "/" + key;
            values[full] = UnescapeValue(trimmed[(eq + 1)..]);
        }
        return new QtIniFile(values);
    }

    /// <summary>Undoes Qt's key escaping: <c>%XX</c> and <c>%UXXXX</c> are characters, <c>\</c> separates groups.</summary>
    public static string UnescapeKey(string key)
    {
        ArgumentNullException.ThrowIfNull(key);
        var sb = new StringBuilder(key.Length);
        for (var i = 0; i < key.Length; i++)
        {
            var c = key[i];
            if (c == '\\') sb.Append('/');
            else if (c == '%' && i + 1 < key.Length && key[i + 1] == 'U' && TryHex(key, i + 2, 4, out var u))
            {
                sb.Append((char)u);
                i += 5;
            }
            else if (c == '%' && i + 2 < key.Length && TryHex(key, i + 1, 2, out var b))
            {
                sb.Append((char)b);
                i += 2;
            }
            else sb.Append(c);
        }
        return sb.ToString();
    }

    /// <summary>
    /// Undoes Qt's value escaping: double quotes keep spaces and commas, <c>\a \b \f \n \r \t \v \" \' \? \\</c>, <c>\x</c>
    /// with up to four hex digits, and a backslash with up to three octal digits. An unquoted comma separates the items
    /// of a list; the items are joined with <c>", "</c>.
    /// </summary>
    public static string UnescapeValue(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        var items = new List<string>();
        var sb = new StringBuilder(value.Length);
        var quoted = false;
        var trailingSpaces = 0;
        var i = 0;
        while (i < value.Length && !quoted && char.IsWhiteSpace(value[i])) i++;
        for (; i < value.Length; i++)
        {
            var c = value[i];
            if (c == '"')
            {
                quoted = !quoted;
                trailingSpaces = 0;
                continue;
            }
            if (c == ',' && !quoted)
            {
                items.Add(sb.ToString(0, sb.Length - trailingSpaces));
                sb.Clear();
                trailingSpaces = 0;
                while (i + 1 < value.Length && char.IsWhiteSpace(value[i + 1])) i++;
                continue;
            }
            if (c == '\\' && i + 1 < value.Length)
            {
                var n = value[++i];
                trailingSpaces = 0;
                switch (n)
                {
                    case 'a': sb.Append('\a'); break;
                    case 'b': sb.Append('\b'); break;
                    case 'f': sb.Append('\f'); break;
                    case 'n': sb.Append('\n'); break;
                    case 'r': sb.Append('\r'); break;
                    case 't': sb.Append('\t'); break;
                    case 'v': sb.Append('\v'); break;
                    case 'x':
                        var hex = 0;
                        var digits = 0;
                        while (digits < 4 && i + 1 < value.Length && Uri.IsHexDigit(value[i + 1]))
                        {
                            hex = hex * 16 + Convert.ToInt32(value[++i].ToString(), 16);
                            digits++;
                        }
                        sb.Append((char)hex);
                        break;
                    case >= '0' and <= '7':
                        var oct = n - '0';
                        var odigits = 1;
                        while (odigits < 3 && i + 1 < value.Length && value[i + 1] is >= '0' and <= '7')
                        {
                            oct = oct * 8 + (value[++i] - '0');
                            odigits++;
                        }
                        sb.Append((char)oct);
                        break;
                    default: sb.Append(n); break;
                }
                continue;
            }
            if (!quoted && char.IsWhiteSpace(c)) trailingSpaces++;
            else trailingSpaces = 0;
            sb.Append(c);
        }
        items.Add(sb.ToString(0, sb.Length - trailingSpaces));
        return string.Join(", ", items);
    }

    private static bool TryHex(string s, int start, int count, out int value)
    {
        value = 0;
        if (start + count > s.Length) return false;
        return int.TryParse(s.AsSpan(start, count), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out value);
    }
}
