// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.

namespace Ft8Client.Integrations.Eqsl;

/// <summary>
/// Whether eQSL accepted a contact. A refusal is <paramref name="Permanent"/> when eQSL turned down the record itself
/// (bad date, call, mode or band): sending the same record again cannot succeed, so it is not retried. It is
/// <paramref name="LoginRefused"/> when eQSL refused the account (username, password or QTH nickname): no contact can go
/// until the login changes, so the caller pauses the account rather than retrying every few minutes.
/// </summary>
public sealed record EqslUploadResult(bool Accepted, string? Error, bool Permanent = false, bool LoginRefused = false);
