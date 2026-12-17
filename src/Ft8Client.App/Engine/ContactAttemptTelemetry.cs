// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.

using Ft8Client.Core;
using Ft8Client.Core.Contacts;
using Ft8Client.Core.Ranking;
using Ft8Client.Core.Logbook;

namespace Ft8Client.App.Engine;

/// <summary>Contact outcome with band/mode and a coarse snapshot of recommendation context; never a station ID.</summary>
public sealed record ContactAttemptTelemetry(string Band, Mode Mode, ContactAttemptResult Result, string Rank, HearsYouKind? Hears, NeedTag? Need = null);
