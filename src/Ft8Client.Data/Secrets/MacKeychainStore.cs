// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.

using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;

namespace Ft8Client.Data.Secrets;

/// <summary>
/// The macOS login keychain, as generic passwords under the service <see cref="DefaultService"/> with the secret's name
/// as the account. Security.framework is called directly, so a secret is never on a command line. While Costas is not
/// signed with a Developer ID, macOS may ask once after an update whether the new copy may read the saved items
/// ("Always Allow" ends that).
/// </summary>
[SupportedOSPlatform("macos")]
public sealed partial class MacKeychainStore(string service = MacKeychainStore.DefaultService) : ISecretStore
{
    /// <summary>The service name the items are kept under (Keychain Access shows it as the item's name).</summary>
    public const string DefaultService = "Costas";

    private const string Security = "/System/Library/Frameworks/Security.framework/Security";
    private const string CoreFoundation = "/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation";
    private const int ErrSecItemNotFound = -25300;

    /// <inheritdoc />
    public bool IsPersistent => true;

    /// <inheritdoc />
    public string? Get(string name)
    {
        var account = Encoding.UTF8.GetBytes(name);
        var serviceBytes = Encoding.UTF8.GetBytes(service);
        var status = FindGenericPassword(IntPtr.Zero, (uint)serviceBytes.Length, serviceBytes, (uint)account.Length, account,
            out var length, out var data, IntPtr.Zero);
        // Not there, or the operator refused this copy of Costas access to it.
        if (status != 0) return null;
        try
        {
            return length == 0 ? string.Empty : Marshal.PtrToStringUTF8(data, (int)length);
        }
        finally
        {
            _ = FreeContent(IntPtr.Zero, data);
        }
    }

    /// <inheritdoc />
    public void Set(string name, string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        var account = Encoding.UTF8.GetBytes(name);
        var serviceBytes = Encoding.UTF8.GetBytes(service);
        var secret = Encoding.UTF8.GetBytes(value);
        var status = FindGenericPasswordItem(IntPtr.Zero, (uint)serviceBytes.Length, serviceBytes, (uint)account.Length, account,
            IntPtr.Zero, IntPtr.Zero, out var item);
        if (status == 0)
        {
            try
            {
                status = ModifyAttributesAndData(item, IntPtr.Zero, (uint)secret.Length, secret);
            }
            finally
            {
                Release(item);
            }
        }
        else if (status == ErrSecItemNotFound)
        {
            status = AddGenericPassword(IntPtr.Zero, (uint)serviceBytes.Length, serviceBytes, (uint)account.Length, account,
                (uint)secret.Length, secret, IntPtr.Zero);
        }
        if (status != 0) throw new InvalidOperationException(Describe(status));
    }

    /// <inheritdoc />
    public void Delete(string name)
    {
        var account = Encoding.UTF8.GetBytes(name);
        var serviceBytes = Encoding.UTF8.GetBytes(service);
        if (FindGenericPasswordItem(IntPtr.Zero, (uint)serviceBytes.Length, serviceBytes, (uint)account.Length, account,
                IntPtr.Zero, IntPtr.Zero, out var item) != 0)
        {
            return;
        }
        try
        {
            _ = ItemDelete(item);
        }
        finally
        {
            Release(item);
        }
    }

    /// <summary>The keychain's reason for <paramref name="status"/>, for the operator.</summary>
    internal static string Describe(int status)
    {
        var text = IntPtr.Zero;
        try
        {
            text = CopyErrorMessageString(status, IntPtr.Zero);
            if (text != IntPtr.Zero && ToString(text) is { Length: > 0 } message) return $"the keychain refused it: {message}";
        }
        catch (EntryPointNotFoundException)
        {
        }
        finally
        {
            if (text != IntPtr.Zero) Release(text);
        }
        return $"the keychain refused it (error {status})";
    }

    private static string? ToString(IntPtr cfString)
    {
        const uint utf8 = 0x08000100; // kCFStringEncodingUTF8
        var buffer = new byte[1024];
        if (!GetCString(cfString, buffer, buffer.Length, utf8)) return null;
        var end = Array.IndexOf(buffer, (byte)0);
        return Encoding.UTF8.GetString(buffer, 0, end < 0 ? buffer.Length : end);
    }

    [LibraryImport(Security, EntryPoint = "SecKeychainFindGenericPassword")]
    private static partial int FindGenericPassword(IntPtr keychain, uint serviceLength, byte[] service, uint accountLength, byte[] account,
        out uint passwordLength, out IntPtr passwordData, IntPtr item);

    [LibraryImport(Security, EntryPoint = "SecKeychainFindGenericPassword")]
    private static partial int FindGenericPasswordItem(IntPtr keychain, uint serviceLength, byte[] service, uint accountLength, byte[] account,
        IntPtr passwordLength, IntPtr passwordData, out IntPtr item);

    [LibraryImport(Security, EntryPoint = "SecKeychainAddGenericPassword")]
    private static partial int AddGenericPassword(IntPtr keychain, uint serviceLength, byte[] service, uint accountLength, byte[] account,
        uint passwordLength, byte[] password, IntPtr item);

    [LibraryImport(Security, EntryPoint = "SecKeychainItemModifyAttributesAndData")]
    private static partial int ModifyAttributesAndData(IntPtr item, IntPtr attributes, uint length, byte[] data);

    [LibraryImport(Security, EntryPoint = "SecKeychainItemDelete")]
    private static partial int ItemDelete(IntPtr item);

    [LibraryImport(Security, EntryPoint = "SecKeychainItemFreeContent")]
    private static partial int FreeContent(IntPtr attributes, IntPtr data);

    [LibraryImport(Security, EntryPoint = "SecCopyErrorMessageString")]
    private static partial IntPtr CopyErrorMessageString(int status, IntPtr reserved);

    [LibraryImport(CoreFoundation, EntryPoint = "CFRelease")]
    private static partial void Release(IntPtr value);

    [LibraryImport(CoreFoundation, EntryPoint = "CFStringGetCString")]
    [return: MarshalAs(UnmanagedType.U1)]
    private static partial bool GetCString(IntPtr value, byte[] buffer, nint size, uint encoding);
}
