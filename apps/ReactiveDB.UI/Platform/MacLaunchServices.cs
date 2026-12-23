// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.Versioning;
using System.Text;

namespace ReactiveDB.UI.Platform;

/// <summary>Calls Launch Services with owned CoreFoundation objects.</summary>
[SupportedOSPlatform("macos")]
internal sealed class MacLaunchServices : IMacLaunchServices
{
    /// <summary>The kCFStringEncodingUTF8 value.</summary>
    private const uint Utf8Encoding = 0x08000100;

    /// <summary>The kLSRolesAll value.</summary>
    private const uint AllRoles = uint.MaxValue;

    /// <summary>The kCFCompareCaseInsensitive value, because Launch Services lowercases bundle identifiers.</summary>
    private const nuint IgnoreCase = 1;

    /// <inheritdoc/>
    public bool IsDefaultHandler(string contentType, string bundleIdentifier)
    {
        var type = CreateString(contentType);
        var expected = nint.Zero;
        var handler = nint.Zero;
        try
        {
            expected = CreateString(bundleIdentifier);
            handler = NativeMethods.CopyDefaultHandler(type, AllRoles);
            return handler != 0 && NativeMethods.CompareStrings(handler, expected, IgnoreCase) == 0;
        }
        finally
        {
            ReleaseIfOwned(handler);
            ReleaseIfOwned(expected);
            ReleaseIfOwned(type);
        }
    }

    /// <inheritdoc/>
    public int RegisterBundle(string bundle)
    {
        var path = Encoding.UTF8.GetBytes(bundle);
        var url = NativeMethods.CreateUrl(0, path, path.Length, isDirectory: 1);
        if (url == 0)
        {
            throw new InvalidOperationException("The application bundle path is not valid.");
        }

        try
        {
            return NativeMethods.RegisterUrl(url, update: 1);
        }
        finally
        {
            NativeMethods.Release(url);
        }
    }

    /// <inheritdoc/>
    public int SetDefaultHandler(string contentType, string bundleIdentifier)
    {
        var type = CreateString(contentType);
        var identifier = nint.Zero;
        try
        {
            identifier = CreateString(bundleIdentifier);
            return NativeMethods.SetDefaultHandler(type, AllRoles, identifier);
        }
        finally
        {
            ReleaseIfOwned(identifier);
            ReleaseIfOwned(type);
        }
    }

    /// <summary>Creates an owned CoreFoundation string.</summary>
    /// <param name="value">The text.</param>
    /// <returns>A string the caller must release.</returns>
    /// <exception cref="InvalidOperationException">CoreFoundation could not allocate the string.</exception>
    private static nint CreateString(string value)
    {
        var created = NativeMethods.CreateString(0, value, Utf8Encoding);
        return created != 0 ? created : throw new InvalidOperationException("CoreFoundation could not create a string.");
    }

    /// <summary>Releases an object unless it was never created.</summary>
    /// <param name="value">The object, or zero.</param>
    private static void ReleaseIfOwned(nint value)
    {
        if (value == 0)
        {
            return;
        }

        NativeMethods.Release(value);
    }
}
