// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using Records = System.Collections.Immutable.ImmutableDictionary<object, ReactiveDB.SqlRecord>;

namespace ReactiveDB;

/// <summary>Maps non-null unique tuples to primary or private row identities.</summary>
internal sealed class SqlUniqueIndex
{
    /// <summary>Storage positions in constraint order.</summary>
    private readonly int[] _positions;

    /// <summary>Storage position of the optional predicate.</summary>
    private readonly int _guardPosition;

    /// <summary>Initializes a new instance of the <see cref="SqlUniqueIndex"/> class.</summary>
    /// <param name="names">Unique key columns.</param>
    /// <param name="layout">Storage schema.</param>
    /// <param name="name">Standalone index identifier, absent for constraints.</param>
    /// <param name="guard">Optional null predicate.</param>
    /// <exception cref="FormatException">An unknown or repeated column was declared.</exception>
    internal SqlUniqueIndex(string[] names, SqlLayout layout, string? name = null, SqlIndexGuard? guard = null)
    {
        Guard = guard;
        _guardPosition = guard is null ? -1 : layout.Selectors.IndexOf(guard.Column);
        if (guard is not null && (_guardPosition < 0 || layout.Columns[_guardPosition].Coded || !guard.Supports(layout.Columns[_guardPosition])))
        {
            throw new FormatException("Unknown or incompatible partial index predicate column.");
        }

        Name = name;

        _positions = Array.ConvertAll(names, layout.Selectors.IndexOf);
        if (Array.IndexOf(_positions, -1) >= 0)
        {
            names = (string[])names.Clone();
            Functions = SqlIndexText.Bind(names, layout, _positions);
        }

        Names = ImmutableHashSet.CreateRange(StringComparer.OrdinalIgnoreCase, names);
        if (Names.Count != names.Length)
        {
            throw new FormatException("A key requires distinct, existing columns.");
        }

        layout.ValidateIndex(_positions);
        Entries = ImmutableDictionary<object, object>.Empty;
    }

    /// <summary>Initializes a new instance of the <see cref="SqlUniqueIndex"/> class with updated entries.</summary>
    /// <param name="source">Shared key bindings.</param>
    /// <param name="entries">Validated index.</param>
    private SqlUniqueIndex(SqlUniqueIndex source, ImmutableDictionary<object, object> entries)
    {
        Functions = source.Functions;
        Guard = source.Guard;
        _guardPosition = source._guardPosition;
        Name = source.Name;
        Names = source.Names;
        _positions = source._positions;
        Entries = entries;
    }

    /// <summary>Gets the text operation per key component for expression indexes.</summary>
    internal string?[]? Functions { get; }

    /// <summary>Gets the predicate restricting this projection.</summary>
    internal SqlIndexGuard? Guard { get; }

    /// <summary>Gets the optional standalone index name.</summary>
    internal string? Name { get; }

    /// <summary>Gets key components in index order.</summary>
    internal int[] Positions => _positions;

    /// <summary>Gets the column names for conflict target resolution.</summary>
    internal ImmutableHashSet<string> Names { get; }

    /// <summary>Gets the immutable owner of each populated key.</summary>
    internal ImmutableDictionary<object, object> Entries { get; }

    /// <summary>Builds canonical key terms using the current column names.</summary>
    /// <param name="columns">Layout at the time of rendering.</param>
    /// <returns>Key fields in declaration order.</returns>
    internal string[] Fields(SqlColumn[] columns)
    {
        var fields = new string[_positions.Length];
        for (var ordinal = 0; ordinal < fields.Length; ordinal++)
        {
            var column = columns[_positions[ordinal]].Name;
            fields[ordinal] = Functions?[ordinal] is { } function ? $"{function}({column})" : column;
        }

        return fields;
    }

    /// <summary>Maps the same immutable entries to renamed columns.</summary>
    /// <param name="layout">New names in original storage order.</param>
    /// <returns>Rebound index.</returns>
    internal SqlUniqueIndex Rebind(SqlLayout layout)
    {
        var names = Fields(layout.Columns);
        var guard = Guard is null ? null : Guard with { Column = layout.Columns[_guardPosition].Name };
        return new(new(names, layout, Name, guard), Entries);
    }

    /// <summary>Checks a conflict target regardless of declaration order.</summary>
    /// <param name="names">Requested columns.</param>
    /// <returns>Whether the target matches exactly.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal bool Matches(string[] names) => Functions is null && Guard is null && Names.Count == names.Length && Names.SetEquals(names);

    /// <summary>Tests query eligibility before looking up candidates.</summary>
    /// <param name="terms">All recognized query conjuncts.</param>
    /// <returns>Whether the projection covers every possible match.</returns>
    internal bool Covers(SqlPredicateTerm[] terms) => Guard is null || Guard.ImpliedBy(terms, _guardPosition);

    /// <summary>Returns no key when any participating column is null.</summary>
    /// <param name="row">Converted row.</param>
    /// <returns>Comparable value or null.</returns>
    internal object? Key(SqlRecord row)
    {
        if (Guard is not null && !Guard.Includes(row.Values[_guardPosition]))
        {
            return null;
        }

        if (_positions.Length == 1)
        {
            return Component(row, 0);
        }

        var parts = new object?[_positions.Length];
        for (var index = 0; index < parts.Length; index++)
        {
            var value = Component(row, index);
            if (value is null)
            {
                return null;
            }

            parts[index] = value;
        }

        return new SqlCompositeKey(parts);
    }

    /// <summary>Removes all original owners before checking replacements so values may swap.</summary>
    /// <param name="before">Original rows.</param>
    /// <param name="after">Proposed rows.</param>
    /// <param name="keys">Identities touched by the statement.</param>
    /// <param name="token">Validation cancellation.</param>
    /// <returns>Validated index for the next snapshot.</returns>
    /// <exception cref="InvalidOperationException">Two surviving rows share a non-null unique key.</exception>
    internal SqlUniqueIndex Apply(Records before, Records after, ICollection<object> keys, CancellationToken token)
    {
        var builder = Entries.ToBuilder();
        foreach (var key in keys)
        {
            token.ThrowIfCancellationRequested();
            if (before.TryGetValue(key, out var original) && Key(original) is { } old)
            {
                _ = builder.Remove(old);
            }
        }

        foreach (var key in keys)
        {
            token.ThrowIfCancellationRequested();
            if (after.TryGetValue(key, out var proposed) && Key(proposed) is { } uniqueKey && !builder.TryAdd(uniqueKey, key))
            {
                throw SqlDiagnostic.Constraint($"Duplicate value for UNIQUE ({string.Join(", ", SqlQuotedNames.Decode([.. Names]))}).");
            }
        }

        return new(this, builder.ToImmutable());
    }

    /// <summary>Projects one stored value while preserving SQL nulls.</summary>
    /// <param name="row">Source record.</param>
    /// <param name="ordinal">Component in the index definition.</param>
    /// <returns>The exact comparison key.</returns>
    private object? Component(SqlRecord row, int ordinal)
    {
        var value = row.Values[_positions[ordinal]];
        return Functions?[ordinal] is { } function && value is string text ? SqlIndexText.Apply(function, text) : value;
    }
}
