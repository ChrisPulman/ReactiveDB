// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Specifies compression for Arrow IPC buffers.</summary>
public enum ArrowIpcCompression
{
    /// <summary>Does not compress buffers.</summary>
    None = 0,

    /// <summary>Compresses buffers using LZ4 frames.</summary>
    Lz4 = 1,

    /// <summary>Compresses buffers using Zstandard.</summary>
    Zstandard = 2,
}
