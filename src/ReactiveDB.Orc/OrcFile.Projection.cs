// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Projects selected root and nested fields from seekable ORC files.</summary>
public static partial class OrcFile
{
    /// <summary>Reads a row window in file order with an optional root or nested field projection.</summary>
    /// <param name="source">Caller-owned seekable ORC input.</param>
    /// <param name="options">Field names, row window and per-stripe decoded byte budget. Names are copied immediately.</param>
    /// <param name="cancellationToken">Cancels range reads and decoding.</param>
    /// <returns>Rows containing the requested fields and their complete nested values.</returns>
    /// <exception cref="ArgumentNullException">The stream or options are null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A range or byte budget is invalid.</exception>
    /// <exception cref="ArgumentException">A field name is null or repeated.</exception>
    /// <exception cref="KeyNotFoundException">A requested root name is absent during enumeration.</exception>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public static IAsyncEnumerable<IReadOnlyDictionary<string, object?>> ReadAsync(Stream source, OrcReadOptions options, CancellationToken cancellationToken) =>
        ReadRowsAsync(ReadBatchesAsync(source, options, CancellationToken.None), cancellationToken);

    /// <summary>Reads all root columns in nonempty stripe batches.</summary>
    /// <param name="source">Seekable ORC source, left open.</param>
    /// <returns>Column batches in file order.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public static IAsyncEnumerable<OrcBatch> ReadBatchesAsync(Stream source) =>
        ReadBatchesAsync(source, CancellationToken.None);

    /// <summary>Reads all columns without creating top-level row dictionaries.</summary>
    /// <param name="source">Seekable ORC source, left open.</param>
    /// <param name="cancellationToken">Cancels reads and decoding.</param>
    /// <returns>One batch for each nonempty stripe.</returns>
    public static IAsyncEnumerable<OrcBatch> ReadBatchesAsync(Stream source, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(source);
        return ReadBatchesCoreAsync(source, MaxStreamBytes, default, 0, ulong.MaxValue, cancellationToken);
    }

    /// <summary>Reads a projected row window as slices of decoded stripe columns.</summary>
    /// <param name="source">Seekable ORC source, left open.</param>
    /// <param name="options">Projection, window and decoded byte limit. Names and paths are copied immediately.</param>
    /// <param name="cancellationToken">Cancels reads and decoding.</param>
    /// <returns>One batch per intersecting nonempty stripe. Retained columns keep their stripe arrays alive.</returns>
    /// <exception cref="ArgumentException">Invalid or conflicting projections.</exception>
    public static IAsyncEnumerable<OrcBatch> ReadBatchesAsync(Stream source, OrcReadOptions options, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentOutOfRangeException.ThrowIfNegative(options.Offset);
        ArgumentOutOfRangeException.ThrowIfNegative(options.Limit.GetValueOrDefault());
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaximumDecodedStripeBytes);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(options.MaximumDecodedStripeBytes, MaxStreamBytes);
        if (options.Columns is not null && options.FieldPaths is not null)
        {
            throw new ArgumentException("Specify either Columns or FieldPaths.", nameof(options));
        }

        var fields = options.FieldPaths is { } paths ? OrcFieldSelection.Snapshot(paths) : null;
        var names = options.Columns is { } columns ? Snapshot(columns) : null;
        var limit = options.Limit is { } length ? (ulong)length : ulong.MaxValue;
        return ReadBatchesCoreAsync(source, options.MaximumDecodedStripeBytes, (names, fields), (ulong)options.Offset, limit, cancellationToken);
    }

    /// <summary>Captures requested fields before deferred execution.</summary>
    /// <param name="columns">Caller-supplied field list.</param>
    /// <returns>Owned field names.</returns>
    /// <exception cref="ArgumentException">Null or duplicate field name.</exception>
    private static string[] Snapshot(IReadOnlyList<string> columns)
    {
        var names = new string[columns.Count];
        var seen = new HashSet<string>(names.Length, StringComparer.Ordinal);
        for (var index = 0; index < names.Length; index++)
        {
            var name = columns[index];
            if (name is null || !seen.Add(name))
            {
                throw new ArgumentException("ORC projection requires unique, non-null names.", nameof(columns));
            }

            names[index] = name;
        }

        return names;
    }

    /// <summary>Binds the requested order and marks all reachable physical columns in one forward pass.</summary>
    /// <param name="types">Directory with parent identifiers preceding child identifiers.</param>
    /// <param name="names">Requested names, or null for the full schema.</param>
    /// <returns>Row layout and optional physical column mask.</returns>
    /// <exception cref="FormatException">Duplicate root names.</exception>
    /// <exception cref="KeyNotFoundException">Requested field is missing.</exception>
    private static (OrcType Root, bool[]? Included) Project(IReadOnlyList<OrcType> types, string[]? names)
    {
        var root = types[0];
        if (names is null)
        {
            return (root, null);
        }

        var ids = IndexFields(root);

        var children = new ulong[names.Length];
        var included = new bool[types.Count];
        for (var index = 0; index < names.Length; index++)
        {
            var id = ids[names[index]];
            children[index] = id;
            included[(int)id] = true;
        }

        for (var id = 1; id < included.Length; id++)
        {
            if (included[id])
            {
                foreach (var child in types[id].Children)
                {
                    included[(int)child] = true;
                }
            }
        }

        return (new(root.Kind, children, names), included);
    }
}
