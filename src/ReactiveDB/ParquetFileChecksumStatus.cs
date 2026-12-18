// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Describes verification of an optional FILE checksum.</summary>
internal enum ParquetFileChecksumStatus
{
    /// <summary>No checksum was supplied.</summary>
    Absent = 0,
    /// <summary>The digest matches the inline bytes.</summary>
    Verified = 1,
    /// <summary>The digest differs from the inline bytes.</summary>
    Mismatch = 2,
    /// <summary>The token or supported digest encoding is invalid.</summary>
    Malformed = 3,
    /// <summary>The algorithm is unknown or deliberately unsupported.</summary>
    Unsupported = 4,
    /// <summary>The token is an opaque object-store tag.</summary>
    Opaque = 5,
    /// <summary>No inline bytes are available for recomputation.</summary>
    NoInlineData = 6,
}
