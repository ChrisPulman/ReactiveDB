// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Controls compression and stripe sizing when writing ORC files.</summary>
[System.Diagnostics.DebuggerDisplay("Compression = {Compression}, BlockSize = {BlockSize}, StripeRows = {StripeRows}")]
public sealed class OrcWriteOptions
{
    /// <summary>Gets the compression codec. The default is no compression.</summary>
    public OrcCompression Compression { get; init; }

    /// <summary>Gets the maximum decoded compression block size in bytes. The default is 256 KiB.</summary>
    /// <remarks>The permitted range is 1 KiB through 4 MiB.</remarks>
    public int BlockSize { get; init; } = 262_144;

    /// <summary>Gets the maximum number of rows per stripe. The default is 256.</summary>
    /// <remarks>The permitted range is one through one million rows.</remarks>
    public int StripeRows { get; init; } = 256;
}
