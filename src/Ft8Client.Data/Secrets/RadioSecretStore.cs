// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.

namespace Ft8Client.Data.Secrets;

/// <summary>
/// The credential store as one radio window sees it. A second radio (<c>--radio 9700</c>) has its own saved logins, so a
/// second callsign there never overwrites the first radio's QRZ, LoTW or logbook keys: each name gets the radio's name
/// in it (<c>Costas:radio:9700:qrz-username</c>). The first radio keeps the plain names it always had.
/// </summary>
public sealed class RadioSecretStore : ISecretStore
{
    private readonly ISecretStore _inner;

    /// <summary>The logins of radio <paramref name="radio"/>, kept in <paramref name="inner"/>.</summary>
    public RadioSecretStore(ISecretStore inner, string radio)
    {
        ArgumentNullException.ThrowIfNull(inner);
        ArgumentException.ThrowIfNullOrWhiteSpace(radio);
        _inner = inner;
        Radio = radio;
    }

    /// <summary>The radio whose logins these are.</summary>
    public string Radio { get; }

    /// <inheritdoc />
    public bool IsPersistent => _inner.IsPersistent;

    /// <summary>The name <paramref name="name"/> is stored under for <paramref name="radio"/>.</summary>
    public static string NameFor(string radio, string name) =>
        name.StartsWith(SecretNames.Prefix, StringComparison.Ordinal)
            ? $"{SecretNames.Prefix}radio:{radio}:{name[SecretNames.Prefix.Length..]}"
            : $"{SecretNames.Prefix}radio:{radio}:{name}";

    /// <inheritdoc />
    public string? Get(string name) => _inner.Get(NameFor(Radio, name));

    /// <inheritdoc />
    public void Set(string name, string value) => _inner.Set(NameFor(Radio, name), value);

    /// <inheritdoc />
    public void Delete(string name) => _inner.Delete(NameFor(Radio, name));
}
