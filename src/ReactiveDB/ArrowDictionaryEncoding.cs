// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Specifies columns and limits for Arrow IPC dictionary encoding.</summary>
[System.Diagnostics.DebuggerDisplay("Columns = {Columns.Count}, MaxEntriesPerColumn = {MaxEntriesPerColumn}, Compression = {Compression}")]
public sealed class ArrowDictionaryEncoding
{
    /// <summary>The default maximum entries per column.</summary>
    private const int DefaultMaxEntries = 65_536;

    /// <summary>The supported maximum entries per column.</summary>
    private const int MaxEntries = 16_777_216;

    /// <summary>The number of nonnegative indices representable by a signed byte.</summary>
    private const int OneByteCapacity = 128;

    /// <summary>The number of nonnegative indices representable by a signed short.</summary>
    private const int TwoByteCapacity = 32_768;

    /// <summary>The Arrow IPC LZ4 frame codec identifier.</summary>
    private const byte Lz4Codec = 0;

    /// <summary>The Arrow IPC Zstandard codec identifier.</summary>
    private const byte ZstandardCodec = 1;

    /// <summary>Initializes a new instance of the <see cref="ArrowDictionaryEncoding"/> class using the default limit and no compression.</summary>
    /// <param name="columns">Unique, nonempty column names, compared using ordinal equality.</param>
    /// <exception cref="ArgumentNullException"><paramref name="columns"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="columns"/> is empty or contains an empty, null, or duplicate name.</exception>
    public ArrowDictionaryEncoding(IEnumerable<string> columns)
        : this(columns, DefaultMaxEntries, ArrowIpcCompression.None)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="ArrowDictionaryEncoding"/> class without compression.</summary>
    /// <param name="columns">Unique, nonempty column names, compared using ordinal equality.</param>
    /// <param name="maxEntriesPerColumn">Maximum dictionary entries per column, from 1 through 16,777,216.</param>
    /// <exception cref="ArgumentNullException"><paramref name="columns"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="columns"/> is empty or contains an empty, null, or duplicate name.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="maxEntriesPerColumn"/> is invalid.</exception>
    public ArrowDictionaryEncoding(IEnumerable<string> columns, int maxEntriesPerColumn)
        : this(columns, maxEntriesPerColumn, ArrowIpcCompression.None)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="ArrowDictionaryEncoding"/> class using the default limit.</summary>
    /// <param name="columns">Unique, nonempty column names, compared using ordinal equality.</param>
    /// <param name="compression">Compression applied to IPC buffers.</param>
    /// <exception cref="ArgumentNullException"><paramref name="columns"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="columns"/> is empty or contains an empty, null, or duplicate name.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="compression"/> is invalid.</exception>
    public ArrowDictionaryEncoding(IEnumerable<string> columns, ArrowIpcCompression compression)
        : this(columns, DefaultMaxEntries, compression)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="ArrowDictionaryEncoding"/> class.</summary>
    /// <param name="columns">Unique, nonempty column names, compared using ordinal equality.</param>
    /// <param name="maxEntriesPerColumn">Maximum dictionary entries per column, from 1 through 16,777,216.</param>
    /// <param name="compression">Compression applied to IPC buffers.</param>
    /// <exception cref="ArgumentNullException"><paramref name="columns"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="columns"/> is empty or contains an empty, null, or duplicate name.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="maxEntriesPerColumn"/> or <paramref name="compression"/> is invalid.</exception>
    public ArrowDictionaryEncoding(IEnumerable<string> columns, int maxEntriesPerColumn, ArrowIpcCompression compression)
    {
        ArgumentNullException.ThrowIfNull(columns);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxEntriesPerColumn);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(maxEntriesPerColumn, MaxEntries);

        Codec = compression switch
        {
            ArrowIpcCompression.None => null,
            ArrowIpcCompression.Lz4 => Lz4Codec,
            ArrowIpcCompression.Zstandard => ZstandardCodec,
            _ => throw new ArgumentOutOfRangeException(nameof(compression)),
        };

        var names = new List<string>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var column in columns)
        {
            if (string.IsNullOrEmpty(column) || !seen.Add(column))
            {
                throw new ArgumentException("Column names must be nonempty and unique.", nameof(columns));
            }

            names.Add(column);
        }

        if (names.Count == 0)
        {
            throw new ArgumentException("At least one column is required.", nameof(columns));
        }

        Columns = names.AsReadOnly();
        MaxEntriesPerColumn = maxEntriesPerColumn;
        Compression = compression;
        IndexWidth = maxEntriesPerColumn switch
        {
            <= OneByteCapacity => sizeof(sbyte),
            <= TwoByteCapacity => sizeof(short),
            _ => sizeof(int),
        };
    }

    /// <summary>Gets the immutable list of dictionary-encoded column names.</summary>
    public IReadOnlyList<string> Columns { get; }

    /// <summary>Gets the maximum number of dictionary entries per column.</summary>
    public int MaxEntriesPerColumn { get; }

    /// <summary>Gets the IPC buffer compression.</summary>
    public ArrowIpcCompression Compression { get; }

    /// <summary>Gets the signed dictionary index width in bytes.</summary>
    internal int IndexWidth { get; }

    /// <summary>Gets the Arrow IPC codec identifier, or null for no compression.</summary>
    internal byte? Codec { get; }
}
