// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.

using FluentAssertions;
using Ft8Client.Data.Secrets;
using Xunit;

namespace Ft8Client.Data.Tests;

// The real login keychain, under a service name of the test's own, removed afterwards. macOS only (CI's macOS job).
public sealed class MacKeychainStoreTests : IDisposable
{
    private readonly string _service = "Costas test " + Guid.NewGuid().ToString("N");

    public void Dispose()
    {
        if (!OperatingSystem.IsMacOS()) return;
        var store = new MacKeychainStore(_service);
        store.Delete("QRZ API key");
        store.Delete("QRZ password");
    }

    [Fact]
    public void Get_NothingSaved_ReturnsNull()
    {
        Assert.SkipUnless(OperatingSystem.IsMacOS(), "The keychain is macOS only.");
        if (!OperatingSystem.IsMacOS()) return;

        new MacKeychainStore(_service).Get("QRZ API key").Should().BeNull();
    }

    [Fact]
    public void Set_ThenGet_ReturnsTheSecretExactly()
    {
        Assert.SkipUnless(OperatingSystem.IsMacOS(), "The keychain is macOS only.");
        if (!OperatingSystem.IsMacOS()) return;
        var store = new MacKeychainStore(_service);

        store.Set("QRZ password", "pä$$ word \"quoted\" ✓");

        store.Get("QRZ password").Should().Be("pä$$ word \"quoted\" ✓");
        store.IsPersistent.Should().BeTrue();
    }

    [Fact]
    public void Set_Twice_KeepsTheNewValueInOneItem()
    {
        Assert.SkipUnless(OperatingSystem.IsMacOS(), "The keychain is macOS only.");
        if (!OperatingSystem.IsMacOS()) return;
        var store = new MacKeychainStore(_service);

        store.Set("QRZ API key", "AAAA-BBBB-CCCC-DDDD");
        store.Set("QRZ API key", "1111-2222-3333-4444");

        store.Get("QRZ API key").Should().Be("1111-2222-3333-4444");
        store.Delete("QRZ API key");
        store.Get("QRZ API key").Should().BeNull("one Delete removes it, so the second Set changed the item rather than adding one");
    }

    [Fact]
    public void Set_EmptyValue_ReadsBackEmpty()
    {
        Assert.SkipUnless(OperatingSystem.IsMacOS(), "The keychain is macOS only.");
        if (!OperatingSystem.IsMacOS()) return;
        var store = new MacKeychainStore(_service);

        store.Set("QRZ password", string.Empty);

        store.Get("QRZ password").Should().BeEmpty();
    }

    [Fact]
    public void Delete_NothingSaved_DoesNothing()
    {
        Assert.SkipUnless(OperatingSystem.IsMacOS(), "The keychain is macOS only.");
        if (!OperatingSystem.IsMacOS()) return;

        var store = new MacKeychainStore(_service);
        store.Delete("QRZ password");

        store.Get("QRZ password").Should().BeNull();
    }

    [Fact]
    public void Get_OtherService_DoesNotSeeTheSecret()
    {
        Assert.SkipUnless(OperatingSystem.IsMacOS(), "The keychain is macOS only.");
        if (!OperatingSystem.IsMacOS()) return;
        new MacKeychainStore(_service).Set("QRZ API key", "AAAA-BBBB");

        new MacKeychainStore(_service + " other").Get("QRZ API key").Should().BeNull();
    }

    [Fact]
    public void Create_OnMac_IsTheKeychain()
    {
        Assert.SkipUnless(OperatingSystem.IsMacOS(), "The keychain is macOS only.");
        if (!OperatingSystem.IsMacOS()) return;

        SecretStoreFactory.Create().Should().BeOfType<MacKeychainStore>();
    }
}
