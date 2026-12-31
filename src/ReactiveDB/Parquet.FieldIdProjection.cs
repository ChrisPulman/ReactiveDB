// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Immutable;

namespace ReactiveDB;

/// <summary>Projects fields using stable schema identifiers.</summary>
public static partial class Parquet
{
    /// <summary>Reads selected fields by schema identifier, independently of their stored names.</summary>
    /// <param name="source">Readable seekable caller-owned stream.</param>
    /// <param name="projection">Output aliases and required schema identifiers.</param>
    /// <param name="cancellationToken">Cancellation signal.</param>
    /// <returns>Rows keyed by the supplied aliases.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <exception cref="ArgumentException">A stream or alias is invalid.</exception>
    /// <exception cref="KeyNotFoundException">A requested identifier is absent.</exception>
    /// <exception cref="FormatException">A requested identifier identifies multiple fields.</exception>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public static IAsyncEnumerable<IReadOnlyDictionary<string, object?>> ReadByFieldIdAsync(
        Stream source,
        IReadOnlyDictionary<string, int> projection,
        CancellationToken cancellationToken) =>
        ReadByFieldIdCore(source, projection, null, cancellationToken);

    /// <summary>Reads selected fields by schema identifier, independently of their stored names.</summary>
    /// <param name="source">Readable seekable caller-owned stream.</param>
    /// <param name="projection">Output aliases and required schema identifiers.</param>
    /// <param name="limits">Per-enumeration read limits.</param>
    /// <param name="cancellationToken">Cancellation signal.</param>
    /// <returns>Rows keyed by the supplied aliases.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <exception cref="ArgumentException">A stream or alias is invalid.</exception>
    /// <exception cref="KeyNotFoundException">A requested identifier is absent.</exception>
    /// <exception cref="FormatException">A requested identifier identifies multiple fields.</exception>
    public static IAsyncEnumerable<IReadOnlyDictionary<string, object?>> ReadByFieldIdAsync(
        Stream source,
        IReadOnlyDictionary<string, int> projection,
        ParquetReadLimits limits,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(limits);
        return ReadByFieldIdCore(source, projection, limits, cancellationToken);
    }

    /// <summary>Maps selected physical fields to requested output aliases.</summary>
    /// <param name="row">Decoded physical fields.</param>
    /// <param name="bindings">Optional aliases and schema paths.</param>
    /// <param name="token">Cancellation during repeated element extraction.</param>
    /// <returns>Original or identifier-projected row.</returns>
    internal static IReadOnlyDictionary<string, object?> ProjectIdentifierRow(
        IReadOnlyDictionary<string, object?> row,
        Dictionary<string, IReadOnlyList<string>>? bindings,
        CancellationToken token)
    {
        if (bindings is null)
        {
            return row;
        }

        var projected = new Dictionary<string, object?>(bindings.Count, StringComparer.Ordinal);
        foreach (var binding in bindings)
        {
            var path = binding.Value;
            projected.Add(binding.Key, IdentifierValue(row[path[0]], path, 1, token));
        }

        return projected;
    }

    /// <summary>Retains selected ancestors and descendants in schema order.</summary>
    /// <param name="schema">Original preorder tree.</param>
    /// <param name="plan">Physical leaf plan.</param>
    /// <param name="include">Selected nodes, expanded in place.</param>
    /// <param name="paths">Physical to logical path translation.</param>
    /// <returns>Reduced tree with the original physical ordinals.</returns>
    internal static NestedProjection CreateIdentifierProjection(List<ParquetSchemaRow> schema, ParquetNestedPlan plan, bool[] include, out ParquetIdentifierPaths paths)
    {
        var parents = IdentityParents(schema, include);
        var counts = new int[schema.Count];
        var pruned = new bool[schema.Count];
        for (var index = schema.Count - 1; index > 0; index--)
        {
            pruned[parents[index]] |= !include[index] || pruned[index];
            if (!include[index])
            {
                continue;
            }

            include[parents[index]] = true;
            counts[parents[index]]++;
        }

        include[0] = true;
        paths = new(schema, parents);
        var rows = new List<ParquetSchemaRow>();
        for (var index = 0; index < schema.Count; index++)
        {
            if (include[index])
            {
                rows.Add(paths.Project(index, pruned[index], counts[index]));
            }
        }

        var leaves = new List<ParquetNestedLeaf>();
        foreach (var leaf in plan.Leaves)
        {
            if (include[leaf.SchemaIndex])
            {
                leaves.Add(leaf);
            }
        }

        return new(rows, leaves);
    }

    /// <summary>Reads selected fields by schema identifier, independently of their stored names.</summary>
    /// <param name="source">Readable seekable caller-owned stream.</param>
    /// <param name="projection">Output aliases and required schema identifiers.</param>
    /// <param name="limits">Per-enumeration read limits.</param>
    /// <param name="cancellationToken">Cancellation signal.</param>
    /// <returns>Rows keyed by the supplied aliases.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <exception cref="ArgumentException">A stream or alias is invalid.</exception>
    /// <exception cref="KeyNotFoundException">A requested identifier is absent.</exception>
    /// <exception cref="FormatException">A requested identifier identifies multiple fields.</exception>
    private static IAsyncEnumerable<IReadOnlyDictionary<string, object?>> ReadByFieldIdCore(
        Stream source,
        IReadOnlyDictionary<string, int> projection,
        ParquetReadLimits? limits,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(projection);
        if (!source.CanRead || !source.CanSeek)
        {
            throw new ArgumentException("The stream must be readable and seekable.", nameof(source));
        }

        var requested = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var entry in projection)
        {
            ArgumentException.ThrowIfNullOrEmpty(entry.Key);
            requested.Add(entry.Key, entry.Value);
        }

        return ReadRowsAsync(source, cancellationToken, identifiers: requested, options: (limits, null));
    }

    /// <summary>Prepares identifier selection using the already validated file layout.</summary>
    /// <param name="prepared">Decoded file metadata and layout.</param>
    /// <param name="identifiers">Optional requested identities.</param>
    /// <param name="projection">Existing nested projection.</param>
    /// <param name="token">Execution cancellation.</param>
    /// <returns>Physical projections and optional alias bindings.</returns>
    private static (NestedProjection? Nested, int[]? Flat, Dictionary<string, IReadOnlyList<string>>? Bindings) PrepareIdentifierProjection(
        in PreparedRead prepared,
        Dictionary<string, int>? identifiers,
        NestedProjection? projection,
        CancellationToken token)
    {
        if (identifiers is null)
        {
            return (projection, null, null);
        }

        var (raw, schema, plan) = prepared.Layout;
        if (schema.Count == 0)
        {
            _ = CountFileMetadataLeaves(prepared.Footer.Metadata);
            var schemaIndex = 0;
            ReadSchemaRows(raw, ref schemaIndex, [], schema, null, token);
        }

        var include = new bool[schema.Count];
        var indices = IndexIdentities(schema);
        var bindings = BindIdentities(schema, identifiers, include, indices);
        if (plan is null)
        {
            return (null, FlatIdentities(include), bindings);
        }

        var nested = CreateIdentifierProjection(schema, plan, include, out var paths);
        foreach (var request in identifiers)
        {
            bindings[request.Key] = paths.Path(indices[request.Value]);
        }

        return (nested, [], bindings);
    }

    /// <summary>Indexes schema identities and remembers ambiguous IDs.</summary>
    /// <param name="schema">Preorder schema.</param>
    /// <returns>Schema indices keyed by ID, with negative indices for duplicates.</returns>
    private static Dictionary<long, int> IndexIdentities(List<ParquetSchemaRow> schema)
    {
        var indices = new Dictionary<long, int>();
        for (var index = 1; index < schema.Count; index++)
        {
            if (schema[index].FieldId is { } id && !indices.TryAdd(id, index))
            {
                indices[id] = -1;
            }
        }

        return indices;
    }

    /// <summary>Resolves requested identifiers to physical schema paths.</summary>
    /// <param name="schema">Preorder schema.</param>
    /// <param name="requested">Requested output names.</param>
    /// <param name="include">Explicitly selected fields.</param>
    /// <param name="indices">Unique schema positions by identity.</param>
    /// <returns>Output aliases and their exact paths.</returns>
    /// <exception cref="FormatException">The identifier is ambiguous.</exception>
    /// <exception cref="KeyNotFoundException">The identifier is absent.</exception>
    private static Dictionary<string, IReadOnlyList<string>> BindIdentities(List<ParquetSchemaRow> schema, Dictionary<string, int> requested, bool[] include, Dictionary<long, int> indices)
    {
        var bindings = new Dictionary<string, IReadOnlyList<string>>(requested.Count, StringComparer.Ordinal);
        foreach (var entry in requested)
        {
            if (!indices.TryGetValue(entry.Value, out var index))
            {
                throw new KeyNotFoundException($"Parquet field identifier {entry.Value} was not found.");
            }

            if (index < 0)
            {
                throw new FormatException($"Ambiguous Parquet field identifier {entry.Value}.");
            }

            include[index] = true;
            bindings.Add(entry.Key, schema[index].Path);
        }

        return bindings;
    }

    /// <summary>Expands selected subtrees without losing physical ancestors.</summary>
    /// <param name="schema">Preorder schema.</param>
    /// <param name="include">Explicit selection flags.</param>
    /// <returns>Parent index for each field.</returns>
    private static int[] IdentityParents(List<ParquetSchemaRow> schema, bool[] include)
    {
        var parents = new int[schema.Count];
        for (var index = 1; index < schema.Count; index++)
        {
            var field = schema[index];
            var parent = index - 1;
            while (schema[parent].Depth >= field.Depth)
            {
                parent = parents[parent];
            }

            parents[index] = parent;
            include[index] |= include[parent];
        }

        return parents;
    }

    /// <summary>Collects zero-based physical ordinals for flat fields.</summary>
    /// <param name="include">Selection by schema index.</param>
    /// <returns>Selected ordinals.</returns>
    private static int[] FlatIdentities(bool[] include)
    {
        var ordinals = new List<int>();
        for (var index = 1; index < include.Length; index++)
        {
            if (include[index])
            {
                ordinals.Add(index - 1);
            }
        }

        return [.. ordinals];
    }

    /// <summary>Follows the bound path without collapsing repetition or nulls.</summary>
    /// <param name="value">Current decoded value.</param>
    /// <param name="path">Resolved logical path.</param>
    /// <param name="index">Next component.</param>
    /// <param name="token">Cancellation during collection reads.</param>
    /// <returns>Selected scalar or immutable collection.</returns>
    private static object? IdentifierValue(object? value, IReadOnlyList<string> path, int index, CancellationToken token)
    {
        if (value is null || index == path.Count)
        {
            return value;
        }

        if (value is ImmutableArray<object?> items)
        {
            var result = ImmutableArray.CreateBuilder<object?>(items.Length);
            foreach (var item in items)
            {
                token.ThrowIfCancellationRequested();
                result.Add(IdentifierValue(item, path, index, token));
            }

            return result.MoveToImmutable();
        }

        if (value is SqlMap map)
        {
            var result = ImmutableArray.CreateBuilder<object?>(map.Count);
            var keys = path[index] == ParquetIdentifierPaths.MapKey;
            for (var entry = 0; entry < map.Count; entry++)
            {
                token.ThrowIfCancellationRequested();
                var pair = map[entry];
                result.Add(IdentifierValue(keys ? pair.Key : pair.Value, path, index + 1, token));
            }

            return result.MoveToImmutable();
        }

        var fields = (IReadOnlyDictionary<string, object?>)value;
        return IdentifierValue(fields[path[index]], path, index + 1, token);
    }

    /// <summary>Validated file layout and metadata shared across the projection and row reader.</summary>
    /// <param name="Footer">Footer and data boundary.</param>
    /// <param name="Layout">Validated row plan.</param>
    /// <param name="Budget">Shared limits for the current enumeration.</param>
    [System.Diagnostics.DebuggerDisplay("Fields = {Layout.Schema.Count}")]
    private readonly record struct PreparedRead(
        (Dictionary<int, object> Metadata, long Start) Footer,
        (List<object> Schema, List<ParquetSchemaRow> Rows, ParquetNestedPlan? Plan) Layout,
        ParquetReadBudget Budget);
}
