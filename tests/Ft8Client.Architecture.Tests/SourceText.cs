// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.

using System.Text;

namespace Ft8Client.Architecture.Tests;

/// <summary>Small C# source helpers: enough lexing to tell comments from code and strings.</summary>
internal static class SourceText
{
    /// <summary>
    /// The source with every comment replaced by spaces (line breaks kept, so positions still match lines). Strings,
    /// verbatim strings, raw strings, interpolated strings and char literals are kept as they are, so a "//" inside a
    /// URL string is not taken for a comment.
    /// </summary>
    public static string WithoutComments(string source)
    {
        var sb = new StringBuilder(source.Length);
        var i = 0;
        CopyCode(source, ref i, sb, stopAtBrace: false);
        return sb.ToString();
    }

    // Copies code until the end of the text, or (inside an interpolation hole) until the brace that closes the hole.
    private static void CopyCode(string s, ref int i, StringBuilder sb, bool stopAtBrace)
    {
        var depth = 0;
        while (i < s.Length)
        {
            var c = s[i];
            var next = i + 1 < s.Length ? s[i + 1] : '\0';
            if (c == '/' && next == '/')
            {
                while (i < s.Length && s[i] != '\n') { sb.Append(s[i] == '\r' ? '\r' : ' '); i++; }
                continue;
            }
            if (c == '/' && next == '*')
            {
                sb.Append("  ");
                i += 2;
                while (i < s.Length && !(s[i] == '*' && i + 1 < s.Length && s[i + 1] == '/'))
                {
                    sb.Append(s[i] is '\n' or '\r' ? s[i] : ' ');
                    i++;
                }
                if (i < s.Length) { sb.Append("  "); i += 2; }
                continue;
            }
            if (c == '\'')
            {
                CopyCharLiteral(s, ref i, sb);
                continue;
            }
            if (c is '"' or '@' or '$' && StartsString(s, i))
            {
                CopyString(s, ref i, sb);
                continue;
            }
            if (stopAtBrace)
            {
                if (c == '{') depth++;
                else if (c == '}')
                {
                    if (depth == 0) return;
                    depth--;
                }
            }
            sb.Append(c);
            i++;
        }
    }

    private static bool StartsString(string s, int i)
    {
        var j = i;
        while (j < s.Length && s[j] is '@' or '$') j++;
        if (j >= s.Length || s[j] != '"') return false;
        // An identifier like name@"x" can't happen in C#; a prefix is only @ or $ runs straight before the quote.
        return j - i <= 4;
    }

    private static void CopyCharLiteral(string s, ref int i, StringBuilder sb)
    {
        sb.Append(s[i++]);
        while (i < s.Length && s[i] != '\'' && s[i] != '\n')
        {
            if (s[i] == '\\' && i + 1 < s.Length) sb.Append(s[i++]);
            sb.Append(s[i++]);
        }
        if (i < s.Length && s[i] == '\'') sb.Append(s[i++]);
    }

    private static void CopyString(string s, ref int i, StringBuilder sb)
    {
        var dollars = 0;
        var verbatim = false;
        while (s[i] is '@' or '$')
        {
            if (s[i] == '$') dollars++;
            else verbatim = true;
            sb.Append(s[i++]);
        }
        var quotes = 0;
        while (i + quotes < s.Length && s[i + quotes] == '"') quotes++;
        if (quotes >= 3)
        {
            CopyRawString(s, ref i, sb, quotes, dollars);
            return;
        }
        sb.Append(s[i++]); // opening quote
        var interpolated = dollars > 0;
        while (i < s.Length)
        {
            var c = s[i];
            if (verbatim && c == '"' && i + 1 < s.Length && s[i + 1] == '"') { sb.Append("\"\""); i += 2; continue; }
            if (!verbatim && c == '\\' && i + 1 < s.Length) { sb.Append(c).Append(s[i + 1]); i += 2; continue; }
            if (c == '"') { sb.Append(c); i++; return; }
            if (!verbatim && c == '\n') return; // unterminated; stop rather than swallow the file
            if (interpolated && c == '{')
            {
                if (i + 1 < s.Length && s[i + 1] == '{') { sb.Append("{{"); i += 2; continue; }
                sb.Append(c);
                i++;
                CopyCode(s, ref i, sb, stopAtBrace: true);
                if (i < s.Length) sb.Append(s[i++]); // closing brace
                continue;
            }
            sb.Append(c);
            i++;
        }
    }

    private static void CopyRawString(string s, ref int i, StringBuilder sb, int quotes, int dollars)
    {
        var fence = new string('"', quotes);
        sb.Append(fence);
        i += quotes;
        var open = new string('{', Math.Max(dollars, 1));
        while (i < s.Length)
        {
            if (string.CompareOrdinal(s, i, fence, 0, quotes) == 0) { sb.Append(fence); i += quotes; return; }
            if (dollars > 0 && string.CompareOrdinal(s, i, open, 0, open.Length) == 0
                && !(i + open.Length < s.Length && s[i + open.Length] == '{'))
            {
                sb.Append(open);
                i += open.Length;
                CopyCode(s, ref i, sb, stopAtBrace: true);
                if (i < s.Length) sb.Append(s[i++]);
                continue;
            }
            sb.Append(s[i++]);
        }
    }

    /// <summary>The first line of a file's text, without a byte order mark.</summary>
    public static string FirstLine(string text)
    {
        if (text.Length > 0 && text[0] == '\uFEFF') text = text[1..];
        var end = text.IndexOf('\n', StringComparison.Ordinal);
        return (end < 0 ? text : text[..end]).TrimEnd('\r');
    }
}
