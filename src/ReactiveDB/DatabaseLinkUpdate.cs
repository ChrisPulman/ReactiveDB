// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Captures a version and its encoded rows for sharing across subscribers.</summary>
[System.Diagnostics.DebuggerDisplay("Version = {Version}, Bytes = {Rows.Length}")]
public sealed class DatabaseLinkUpdate
{
    /// <summary>Initializes a new instance of the <see cref="DatabaseLinkUpdate"/> class.</summary>
    /// <param name="version">Committed version.</param>
    /// <param name="rows">UTF-8 JSON array copied at construction.</param>
    /// <exception cref="ArgumentNullException">The row buffer is null.</exception>
    public DatabaseLinkUpdate(long version, byte[] rows)
    {
        ArgumentNullException.ThrowIfNull(rows);
        Version = version;
        Rows = (byte[])rows.Clone();
    }

    /// <summary>Gets the committed version.</summary>
    public long Version { get; }

    /// <summary>Gets a read-only view of the shared encoded snapshot.</summary>
    public ReadOnlyMemory<byte> Rows { get; }
}
