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
using Ft8Client.Tests.Shared;

namespace Ft8Client.Data.Tests;

// secret-tool stand-ins are shell scripts, so these run on Linux (and macOS) only.
public sealed class SecretToolStoreTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "costas-secret-tool-" + Guid.NewGuid().ToString("N"));

    public SecretToolStoreTests() => Directory.CreateDirectory(_dir);

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private string Script(string body)
    {
        var path = Path.Combine(_dir, "secret-tool");
        ExecutableScript.Write(path, "#!/bin/sh\n" + body + "\n");
        return path;
    }

    [Fact]
    public void Set_NoKeyringRunning_ThrowsWithTheKeyringsReason()
    {
        if (OperatingSystem.IsWindows()) return;
        var store = new SecretToolStore(Script("cat >/dev/null; echo 'secret-tool: The name org.freedesktop.secrets was not provided by any .service files' >&2; exit 1"));

        var act = () => store.Set("Costas:test", "AAAA-BBBB");

        act.Should().Throw<InvalidOperationException>().WithMessage("The name org.freedesktop.secrets was not provided by any .service files");
    }

    [Fact]
    public void Get_StoredSecret_ReturnsItWithoutTheNewline()
    {
        if (OperatingSystem.IsWindows()) return;
        var store = new SecretToolStore(Script("echo AAAA-BBBB"));

        store.Get("Costas:test").Should().Be("AAAA-BBBB");
    }

    [Fact]
    public void Set_SecretOnStandardInput_ReachesSecretToolAndNotItsArguments()
    {
        if (OperatingSystem.IsWindows()) return;
        var got = Path.Combine(_dir, "got.txt");
        var store = new SecretToolStore(Script($"cat > '{got}'; echo \"$@\" >> '{got}'"));

        store.Set("Costas:test", "AAAA-BBBB");

        File.ReadAllText(got).Should().Be("AAAA-BBBBstore --label Costas:test ft8client Costas:test\n");
    }

    [Fact]
    public void TryGet_NothingStored_ReturnsTrueWithNull()
    {
        if (OperatingSystem.IsWindows()) return;
        var store = new SecretToolStore(Script("exit 1"));

        store.TryGet("Costas:test", out var value).Should().BeTrue();
        value.Should().BeNull();
        store.Get("Costas:test").Should().BeNull();
    }

    [Fact]
    public void TryGet_KeyringNotRunning_ReturnsFalse()
    {
        if (OperatingSystem.IsWindows()) return;
        var store = new SecretToolStore(Script("echo 'secret-tool: The name org.freedesktop.secrets was not provided by any .service files' >&2; exit 1"));

        store.TryGet("Costas:test", out var value).Should().BeFalse();
        value.Should().BeNull();
        store.Get("Costas:test").Should().BeNull();
    }

    [Fact]
    public void TryGet_SecretToolRemoved_ReturnsFalseInsteadOfThrowing()
    {
        if (OperatingSystem.IsWindows()) return;
        var store = new SecretToolStore(Path.Combine(_dir, "no-such-secret-tool"));

        store.TryGet("Costas:test", out _).Should().BeFalse();
        store.Get("Costas:test").Should().BeNull();
    }

    [Fact]
    public void Get_ThroughTheCache_StartsSecretToolOncePerName()
    {
        if (OperatingSystem.IsWindows()) return;
        var count = Path.Combine(_dir, "count.txt");
        var store = new CachingSecretStore(new SecretToolStore(Script($"echo x >> '{count}'; [ \"$3\" = Costas:qrz-username ] && echo TESTER || exit 1")));

        for (var i = 0; i < 25; i++)
        {
            store.Get("Costas:qrz-username").Should().Be("TESTER");
            store.Get("Costas:qrz-password").Should().BeNull();
        }

        File.ReadAllLines(count).Should().HaveCount(2);
    }
}
