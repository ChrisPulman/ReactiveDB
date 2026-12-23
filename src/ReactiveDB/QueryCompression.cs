// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Explicit compression formats supported by stream queries.</summary>
public enum QueryCompression
{
    /// <summary>GZip framing.</summary>
    GZip = 0,
    /// <summary>Brotli framing.</summary>
    Brotli = 1,
    /// <summary>ZLib framing.</summary>
    ZLib = 2,
    /// <summary>Zstandard framing.</summary>
    Zstandard = 3,
}
