// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.

namespace Ft8Client.Integrations.Lotw;

/// <summary>
/// The parts a first LoTW download is split into when the whole report will not come in time (issue #219 follow-up,
/// ticket #298): everything up to the end of the year <see cref="Years"/> years back, then one part for each year since,
/// ending with the year the sweep started. LoTW's <c>qso_startdate</c> and <c>qso_enddate</c> pick the contacts by the
/// day they were made (read from LoTW's developer page, 2026-12-22).
/// </summary>
public static class LotwSweep
{
    /// <summary>How many single years the sweep asks for before the one part that holds everything older.</summary>
    public const int Years = 10;

    /// <summary>The number of parts.</summary>
    public const int Count = Years + 1;

    /// <summary>
    /// The days of part <paramref name="index"/> (0 to <see cref="Count"/> - 1) of a sweep started in
    /// <paramref name="startYear"/>. A null end of the range has no limit.
    /// </summary>
    public static (DateOnly? Start, DateOnly? End) Part(int startYear, int index)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, Count);
        var oldest = startYear - Years;
        if (index == 0) return (null, new DateOnly(oldest, 12, 31));
        var year = oldest + index;
        return (new DateOnly(year, 1, 1), new DateOnly(year, 12, 31));
    }
}
