// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.


namespace Ft8Client.Data.Settings;

/// <summary>Optional real-time uploads to Club Log. The personal API token is in the secret store.</summary>
public sealed class ClubLogOptions
{
    /// <summary>Upload each newly logged contact. Off until the operator turns it on.</summary>
    public bool UploadOnComplete { get; set; }

    /// <summary>Set while Club Log has refused the login and uploads are stopped; null otherwise.</summary>
    public ClubLogStop? Stop { get; set; }
}
