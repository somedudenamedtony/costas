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

public sealed class CachingSecretStoreTests
{
    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = new(2027, 1, 2, 20, 0, 0, TimeSpan.Zero);

        public override DateTimeOffset GetUtcNow() => Now;
    }

    // A store that counts how often it is asked and can be made to fail, like a keyring that is not running.
    private sealed class CountingStore(bool isChecked = true) : ICheckedSecretStore
    {
        public Dictionary<string, string> Values { get; } = new(StringComparer.Ordinal);
        public int Reads { get; private set; }
        public bool Down { get; set; }
        public bool RefuseWrites { get; set; }
        public bool ThrowOnDelete { get; set; }
        public Action? DuringRead { get; set; }
        public bool IsPersistent => true;

        public string? Get(string name) => TryGet(name, out var v) ? v : null;

        public bool TryGet(string name, out string? value)
        {
            Reads++;
            value = null;
            DuringRead?.Invoke();
            if (Down && isChecked) return false;
            value = Values.GetValueOrDefault(name);
            return true;
        }

        public void Set(string name, string value)
        {
            if (RefuseWrites) throw new InvalidOperationException("the keyring did not answer within 2 minutes");
            Values[name] = value;
        }

        public void Delete(string name)
        {
            if (ThrowOnDelete) throw new InvalidOperationException("delete failed");
            Values.Remove(name);
        }
    }

    // A plain store (no TryGet), like the Windows Credential Manager.
    private sealed class PlainStore : ISecretStore
    {
        public int Reads { get; private set; }
        public bool IsPersistent => false;
        public string? Get(string name) { Reads++; return name == "a" ? "1" : null; }
        public void Set(string name, string value) { }
        public void Delete(string name) { }
    }

    [Fact]
    public void Get_AskedManyTimes_ReadsTheStoreOnce()
    {
        var inner = new CountingStore();
        inner.Values["Costas:qrz-username"] = "TESTER";
        var store = new CachingSecretStore(inner);

        for (var i = 0; i < 60; i++) store.Get("Costas:qrz-username").Should().Be("TESTER");

        inner.Reads.Should().Be(1);
    }

    [Fact]
    public void Get_NothingStored_KeepsTheMissAndDoesNotAskAgain()
    {
        var inner = new CountingStore();
        var store = new CachingSecretStore(inner);

        store.Get("Costas:qrz-password").Should().BeNull();
        store.Get("Costas:qrz-password").Should().BeNull();

        inner.Reads.Should().Be(1);
    }

    [Fact]
    public void Get_StoreDown_ReturnsNullAndAsksAgainOnlyAfterTheWait()
    {
        var clock = new Clock();
        var inner = new CountingStore { Down = true };
        inner.Values["k"] = "v";
        var store = new CachingSecretStore(inner, clock);

        store.Get("k").Should().BeNull();
        clock.Now += CachingSecretStore.FailureWait - TimeSpan.FromSeconds(1);
        store.Get("k").Should().BeNull();
        inner.Reads.Should().Be(1);

        inner.Down = false;
        clock.Now += TimeSpan.FromSeconds(1);
        store.Get("k").Should().Be("v");
        store.Get("k").Should().Be("v");
        inner.Reads.Should().Be(2);
    }

    [Fact]
    public void Get_StoreWithoutTryGet_KeepsItsAnswers()
    {
        var inner = new PlainStore();
        var store = new CachingSecretStore(inner);

        store.Get("a").Should().Be("1");
        store.Get("a").Should().Be("1");
        store.Get("b").Should().BeNull();
        store.Get("b").Should().BeNull();

        inner.Reads.Should().Be(2);
        store.IsPersistent.Should().BeFalse();
    }

    [Fact]
    public void Set_AfterARead_NextReadGivesTheNewValueWithoutAskingTheStore()
    {
        var inner = new CountingStore();
        inner.Values["k"] = "old";
        var store = new CachingSecretStore(inner);
        store.Get("k");

        store.Set("k", "new");

        store.Get("k").Should().Be("new");
        inner.Values["k"].Should().Be("new");
        inner.Reads.Should().Be(1);
    }

    [Fact]
    public void Set_WhileTheStoreIsDown_ClearsTheWaitSoTheNewValueIsRead()
    {
        var clock = new Clock();
        var inner = new CountingStore { Down = true };
        var store = new CachingSecretStore(inner, clock);
        store.Get("k").Should().BeNull();
        inner.Down = false;

        store.Set("k", "saved");

        store.Get("k").Should().Be("saved");
    }

    [Fact]
    public void Set_StoreRefuses_ThrowsAndKeepsTheOldValue()
    {
        var inner = new CountingStore();
        inner.Values["k"] = "old";
        var store = new CachingSecretStore(inner);
        store.Get("k");
        inner.RefuseWrites = true;

        var act = () => store.Set("k", "new");

        act.Should().Throw<InvalidOperationException>();
        store.Get("k").Should().Be("old");
    }

    [Fact]
    public void Delete_AfterARead_NextReadAsksTheStoreAndFindsNothing()
    {
        var inner = new CountingStore();
        inner.Values["k"] = "v";
        var store = new CachingSecretStore(inner);
        store.Get("k");

        store.Delete("k");

        store.Get("k").Should().BeNull();
        store.Get("k").Should().BeNull();
        inner.Reads.Should().Be(2);
    }

    [Fact]
    public void Delete_StoreThrows_ForgetsTheValueAndRethrows()
    {
        var inner = new CountingStore { ThrowOnDelete = true };
        inner.Values["k"] = "v";
        var store = new CachingSecretStore(inner);
        store.Get("k");

        var act = () => store.Delete("k");

        act.Should().Throw<InvalidOperationException>();
        store.Get("k").Should().Be("v"); // still in the store, so read again
        inner.Reads.Should().Be(2);
    }

    [Fact]
    public void Get_WriteLandsDuringTheRead_DoesNotKeepTheOlderAnswer()
    {
        var inner = new CountingStore();
        inner.Values["k"] = "old";
        var store = new CachingSecretStore(inner);
        inner.DuringRead = () =>
        {
            inner.DuringRead = null;
            store.Set("k", "new"); // the Settings window saves while the background read is in flight
        };

        store.Get("k"); // this read may see either value, but must not keep "old"

        store.Get("k").Should().Be("new");
    }

    [Fact]
    public void Get_ManyThreadsAtOnce_AllSeeTheValue()
    {
        var inner = new CountingStore();
        inner.Values["k"] = "v";
        var store = new CachingSecretStore(inner);

        var results = new string?[200];
        Parallel.For(0, results.Length, i => results[i] = store.Get("k"));

        results.Should().AllBe("v");
    }

    [Fact]
    public void Constructor_NoStore_Throws()
    {
        var act = () => new CachingSecretStore(null!);

        act.Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public void ForLinux_SecretToolInstalled_ReadsThroughTheCache()
    {
        SecretStoreFactory.ForLinux(secretToolInstalled: true).Should().BeOfType<CachingSecretStore>()
            .Which.IsPersistent.Should().BeTrue();
        SecretStoreFactory.ForLinux(secretToolInstalled: false).Should().BeOfType<InMemorySecretStore>();
    }

    [Fact]
    public void ReadOnScreen_TwoProfiles_HasTheQrzLoginAndEachProfilesLogins()
    {
        var names = SecretNames.ReadOnScreen(["p1", "p2"]);

        names.Should().Contain([SecretNames.QrzUsername, SecretNames.QrzPassword, SecretNames.HamQthUsername, SecretNames.HamQthPassword,
            SecretNames.QrzLogbookKey("p1"), SecretNames.LotwPassword("p2"), SecretNames.ClubLogToken("p2")]);
        names.Should().OnlyHaveUniqueItems();
    }
}
