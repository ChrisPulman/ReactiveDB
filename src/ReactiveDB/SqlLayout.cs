// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using System.Text.RegularExpressions;
using Row = System.Collections.Generic.IReadOnlyDictionary<string, object?>;

namespace ReactiveDB;

/// <summary>Binds a persisted SQL table declaration to a reflection-free index and row factory.</summary>
internal sealed class SqlLayout
{
    /// <summary>Table-level key declaration.</summary>
    private static readonly Regex Primary = new(
        @"\APRIMARY\s+KEY\s*\(\s*(?<names>\w+(?:\s*,\s*\w+)*)\s*\)\z",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking,
        TimeSpan.FromSeconds(1));

    /// <summary>Index components in declaration order.</summary>
    private readonly int[] _keys;

    /// <summary>Sequence shared across forks so concurrent candidates never reuse a hidden identity.</summary>
    private long _identity;

    /// <summary>Initializes a new instance of the <see cref="SqlLayout"/> class.</summary>
    /// <param name="declaration">Column definitions and constraints.</param>
    /// <exception cref="FormatException">Missing columns or invalid key declaration.</exception>
    internal SqlLayout(string declaration)
    {
        Declaration = declaration;
        var columns = new List<SqlColumn>();
        var keys = ImmutableHashSet.CreateBuilder<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var field in SqlGrammar.Split(declaration))
        {
            var primary = Primary.Match(field);
            if (primary.Success)
            {
                DeclareKey(keys, primary.Groups["names"].Value.Split(',', StringSplitOptions.TrimEntries));
                continue;
            }

            var column = new SqlColumn(field);
            if (column.Primary)
            {
                DeclareKey(keys, [column.Name]);
            }

            columns.Add(column);
        }

        Columns = columns.ToArray();
        KeyColumns = keys.ToImmutable();
        _keys = Bind();
    }

    /// <summary>Gets the schema persisted with a newly created table.</summary>
    internal string Declaration { get; }

    /// <summary>Gets columns in storage order.</summary>
    internal SqlColumn[] Columns { get; }

    /// <summary>Gets the names accepted by ON CONFLICT.</summary>
    internal ImmutableHashSet<string> KeyColumns { get; }

    /// <summary>Gets visible query accessors.</summary>
    internal OrderedDictionary<string, Func<SqlRecord, object?>> Selectors { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Gets missing-column defaults in SQL insert order.</summary>
    internal Dictionary<string, object?> Defaults { get; } = [];

    /// <summary>Converts an insert or replacement into an owned row.</summary>
    /// <param name="input">Named scalar values.</param>
    /// <returns>A validated record.</returns>
    internal SqlRecord Create(Row input)
    {
        var values = new object?[Columns.Length];
        for (var index = 0; index < values.Length; index++)
        {
            values[index] = input[Columns[index].Name];
        }

        return Build(values, null);
    }

    /// <summary>Converts values and assigns an explicit key or a private identity for duplicate rows.</summary>
    /// <param name="values">Owned storage in column order.</param>
    /// <param name="identity">Recovered identity of a keyless row.</param>
    /// <returns>Indexed record.</returns>
    /// <exception cref="InvalidOperationException">Null in a required column.</exception>
    internal SqlRecord Build(object?[] values, long? identity)
    {
        for (var index = 0; index < Columns.Length; index++)
        {
            var column = Columns[index];
            values[index] = column.ConvertValue(values[index]);
            if (values[index] is null && (column.Required || KeyColumns.Contains(column.Name)))
            {
                throw new InvalidOperationException($"Column '{column.Name}' cannot be null.");
            }
        }

        var key = _keys.Length switch
        {
            0 => Identity(identity),
            1 => values[_keys[0]]!,
            _ => Composite(values),
        };

        return new(key, values);
    }

    /// <summary>Validates a primary key declaration.</summary>
    /// <param name="keys">Columns already declared.</param>
    /// <param name="names">Proposed key.</param>
    /// <exception cref="FormatException">Multiple or duplicate keys.</exception>
    private static void DeclareKey(ImmutableHashSet<string>.Builder keys, ReadOnlySpan<string> names)
    {
        if (keys.Count != 0)
        {
            throw new FormatException("A table can have only one primary key.");
        }

        foreach (var name in names)
        {
            if (!keys.Add(name))
            {
                throw new FormatException($"Repeated primary key column '{name}'.");
            }
        }
    }

    /// <summary>Allocates new identities atomically or advances the sequence during single-threaded recovery.</summary>
    /// <param name="recovered">Optional stored key.</param>
    /// <returns>The row identity.</returns>
    private long Identity(long? recovered)
    {
        if (recovered is not long stored)
        {
            return Interlocked.Increment(ref _identity);
        }

        Volatile.Write(ref _identity, Math.Max(Volatile.Read(ref _identity), stored));
        return stored;
    }

    /// <summary>Copies only the components of a multi-column key.</summary>
    /// <param name="values">Converted values in declaration order.</param>
    /// <returns>Comparable key.</returns>
    private SqlCompositeKey Composite(object?[] values)
    {
        var parts = new object?[_keys.Length];
        for (var index = 0; index < parts.Length; index++)
        {
            parts[index] = values[_keys[index]];
        }

        return new(parts);
    }

    /// <summary>Resolves key components and column accessors once.</summary>
    /// <returns>Key positions.</returns>
    /// <exception cref="FormatException">Invalid column names.</exception>
    private int[] Bind()
    {
        var positions = new List<int>(KeyColumns.Count);
        for (var index = 0; index < Columns.Length; index++)
        {
            var offset = index;
            var name = Columns[index].Name;
            if (!Selectors.TryAdd(name, row => row.Values[offset]))
            {
                throw new FormatException($"Repeated column '{name}'.");
            }

            Defaults.Add(name, Columns[index].DefaultValue);
            if (KeyColumns.Contains(name))
            {
                positions.Add(index);
            }
        }

        if (positions.Count != KeyColumns.Count)
        {
            throw new FormatException("Unknown primary key column.");
        }

        return positions.ToArray();
    }
}
