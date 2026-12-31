// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.InteropServices.JavaScript;
using System.Runtime.Versioning;

namespace ReactiveDB.Browser;

/// <summary>Remembers acknowledged saves outside IndexedDB, so that the sample notices lost data.</summary>
[SupportedOSPlatform("browser")]
internal static partial class LocalStorageJavaScript
{
    /// <summary>Reads a value.</summary>
    /// <param name="key">Storage key.</param>
    /// <returns>The value, or null when it is absent.</returns>
    [JSImport("globalThis.localStorage.getItem")]
    internal static partial string? GetItem(string key);

    /// <summary>Stores a value.</summary>
    /// <param name="key">Storage key.</param>
    /// <param name="value">New value.</param>
    [JSImport("globalThis.localStorage.setItem")]
    internal static partial void SetItem(string key, string value);
}
