// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using System.Text.RegularExpressions;

namespace ReactiveDB;

/// <summary>Tracks accepted proposals for one statement without modifying the stored indexes.</summary>
/// <param name="rows">Rows before the write.</param>
/// <param name="indexes">Unique keys participating in this action.</param>
/// <param name="ignore">Skip existing owners instead of updating them.</param>
/// <param name="primary">Also ignore conflicts on the declared primary key.</param>
internal sealed class SqlIndexConflict(
    ImmutableDictionary<object, SqlRecord> rows,
    SqlUniqueIndex[] indexes,
    bool ignore,
    bool primary) : ISqlConflict<object, SqlRecord>
{
    /// <summary>Keys accepted for each constraint.</summary>
    private readonly HashSet<object>[] _seen = Array.ConvertAll(indexes, static _ => new HashSet<object>());

    /// <summary>Current keys, recorded only after every constraint accepts a proposal.</summary>
    private readonly object?[] _keys = new object?[indexes.Length];

    /// <summary>Primary identities for untargeted ignore operations.</summary>
    private readonly HashSet<object>? _primary = primary ? [] : null;

    /// <inheritdoc/>
    public bool Accept(SqlRecord row)
    {
        if (_primary is not null && (rows.ContainsKey(row.Key) || _primary.Contains(row.Key)))
        {
            return false;
        }

        for (var index = 0; index < indexes.Length; index++)
        {
            var key = indexes[index].Key(row);
            _keys[index] = key;
            if (key is not null && (_seen[index].Contains(key) || (ignore && indexes[index].Entries.ContainsKey(key))))
            {
                return false;
            }
        }

        Remember(row.Key);
        return true;
    }

    /// <inheritdoc/>
    /// <exception cref="InvalidOperationException">An unmatched proposal conflicts with a different primary key.</exception>
    public object Resolve(SqlRecord row)
    {
        var index = indexes[0];
        if (index.Key(row) is { } value && index.Entries.TryGetValue(value, out var owner))
        {
            return owner;
        }

        return rows.ContainsKey(row.Key) ? throw new InvalidOperationException("Duplicate primary key outside the conflict target.") : row.Key;
    }

    /// <summary>Resolves explicit unique keys or an unambiguous implicit target.</summary>
    /// <param name="groups">Parsed conflict clause.</param>
    /// <param name="layout">Available primary key.</param>
    /// <param name="rows">Primary index.</param>
    /// <param name="indexes">Secondary indexes.</param>
    /// <returns>Secondary resolution or null for ordinary primary-key processing.</returns>
    /// <exception cref="FormatException">Ambiguous conflict action.</exception>
    internal static SqlIndexConflict? Bind(GroupCollection groups, SqlLayout layout, ImmutableDictionary<object, SqlRecord> rows, SqlUniqueIndex[] indexes)
    {
        var ignore = groups["skip"].Success || groups["conflict"].ValueSpan.Equals("IGNORE", StringComparison.OrdinalIgnoreCase);
        var target = groups["target"];
        if (target.Success)
        {
            var names = target.Value.Split(',', StringSplitOptions.TrimEntries);
            foreach (var index in indexes)
            {
                if (index.Matches(names))
                {
                    return new(rows, [index], ignore, false);
                }
            }

            return null;
        }

        if (ignore)
        {
            return new(rows, indexes, true, !layout.KeyColumns.IsEmpty);
        }

        if (!groups["change"].Success && !groups["conflict"].Success)
        {
            return null;
        }

        return indexes.Length == 1 && layout.KeyColumns.IsEmpty
            ? new(rows, indexes, false, false)
            : throw new FormatException("Specify a conflict target when multiple unique or primary keys exist.");
    }

    /// <summary>Reserves the non-null keys of an accepted proposal.</summary>
    /// <param name="identity">Row identity.</param>
    private void Remember(object identity)
    {
        _ = _primary?.Add(identity);
        for (var index = 0; index < _keys.Length; index++)
        {
            if (_keys[index] is { } key)
            {
                _ = _seen[index].Add(key);
            }
        }
    }
}
