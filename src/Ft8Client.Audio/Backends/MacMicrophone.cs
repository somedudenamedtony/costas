// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.

using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace Ft8Client.Audio.Backends;

/// <summary>Whether macOS lets Costas record audio (<c>AVAuthorizationStatus</c>).</summary>
public enum MicrophoneAccess
{
    /// <summary>Not asked yet: macOS asks the operator when Costas first opens an input.</summary>
    NotDetermined = 0,

    /// <summary>A policy (parental controls, a managed Mac) forbids it.</summary>
    Restricted = 1,

    /// <summary>The operator said no, or turned Costas off in Privacy &amp; Security.</summary>
    Denied = 2,

    /// <summary>Allowed.</summary>
    Authorized = 3,

    /// <summary>The status could not be read.</summary>
    Unknown = -1,
}

/// <summary>
/// macOS's microphone permission. Every audio input, a radio's USB sound card included, counts as a microphone. Without
/// the permission Core Audio still opens the device but delivers silence, so Costas would hear nothing and not know why;
/// it checks first and says what to do instead.
/// </summary>
[SupportedOSPlatform("macos")]
public static partial class MacMicrophone
{
    private const string ObjC = "/usr/lib/libobjc.A.dylib";
    private const string AvFoundation = "/System/Library/Frameworks/AVFoundation.framework/AVFoundation";

    /// <summary>The current permission, read from <c>[AVCaptureDevice authorizationStatusForMediaType:AVMediaTypeAudio]</c>.</summary>
    public static MicrophoneAccess Status()
    {
        try
        {
            if (!NativeLibrary.TryLoad(AvFoundation, out _)) return MicrophoneAccess.Unknown;
            var device = GetClass("AVCaptureDevice");
            var nsString = GetClass("NSString");
            if (device == IntPtr.Zero || nsString == IntPtr.Zero) return MicrophoneAccess.Unknown;
            // AVMediaTypeAudio is the string "soun".
            var audio = SendPointer(nsString, Selector("stringWithUTF8String:"), "soun");
            if (audio == IntPtr.Zero) return MicrophoneAccess.Unknown;
            var status = SendLong(device, Selector("authorizationStatusForMediaType:"), audio);
            return status is >= 0 and <= 3 ? (MicrophoneAccess)status : MicrophoneAccess.Unknown;
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
        {
            return MicrophoneAccess.Unknown;
        }
    }

    [LibraryImport(ObjC, EntryPoint = "objc_getClass", StringMarshalling = StringMarshalling.Utf8)]
    private static partial IntPtr GetClass(string name);

    [LibraryImport(ObjC, EntryPoint = "sel_registerName", StringMarshalling = StringMarshalling.Utf8)]
    private static partial IntPtr Selector(string name);

    [LibraryImport(ObjC, EntryPoint = "objc_msgSend", StringMarshalling = StringMarshalling.Utf8)]
    private static partial IntPtr SendPointer(IntPtr receiver, IntPtr selector, string argument);

    [LibraryImport(ObjC, EntryPoint = "objc_msgSend")]
    private static partial long SendLong(IntPtr receiver, IntPtr selector, IntPtr argument);
}
