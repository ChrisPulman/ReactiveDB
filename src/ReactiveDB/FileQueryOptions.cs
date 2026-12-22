// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Bounds whole-file materialization by SQL file table functions.</summary>
[System.Diagnostics.DebuggerDisplay("Maximum whole-file bytes: {MaxWholeFileBytes}")]
public sealed class FileQueryOptions
{
    /// <summary>Default whole-file byte limit of sixteen mebibytes.</summary>
    private const int DefaultMaximumBytes = 16 * 1024 * 1024;

    /// <summary>Initializes a new instance of the <see cref="FileQueryOptions"/> class.</summary>
    /// <param name="maxWholeFileBytes">Maximum bytes read from each whole-file input, including zero.</param>
    /// <exception cref="ArgumentOutOfRangeException">The limit is negative or exceeds the maximum array length.</exception>
    public FileQueryOptions(int maxWholeFileBytes)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(maxWholeFileBytes);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(maxWholeFileBytes, Array.MaxLength);
        MaxWholeFileBytes = maxWholeFileBytes;
    }

    /// <summary>Gets the maximum number of bytes materialized per whole-file input.</summary>
    public int MaxWholeFileBytes { get; }

    /// <summary>Gets the shared immutable default options.</summary>
    internal static FileQueryOptions Default { get; } = new(DefaultMaximumBytes);
}
