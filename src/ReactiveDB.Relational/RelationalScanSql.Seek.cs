// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text;

namespace ReactiveDB;

/// <summary>Builds exclusive lexicographic bounds for live table scans.</summary>
internal static partial class RelationalScanSql
{
    /// <summary>Bounds expression depth on all providers.</summary>
    private const int MaximumSeekKeys = 32;

    /// <summary>SQL conjunction.</summary>
    private const string Conjunction = " AND ";

    /// <summary>Adds one or both bounds after any ordinary filters.</summary>
    /// <param name="sql">Command being constructed.</param>
    /// <param name="dialect">Identifier and null conventions.</param>
    /// <param name="relation">Quoted table reference.</param>
    /// <param name="options">Scan settings.</param>
    /// <param name="parameters">Values bound by name.</param>
    /// <returns>The updated bindings.</returns>
    /// <exception cref="ArgumentException">The requested window has no valid seek ordering.</exception>
    private static Dictionary<string, object?>? Seek(StringBuilder sql, RelationalDialect dialect, string relation, RelationalScan options, Dictionary<string, object?>? parameters)
    {
        if (options.After is null && options.Before is null)
        {
            return parameters;
        }

        parameters ??= [];
        var keys = options.OrderBy;
        if (keys.Count is 0 or > MaximumSeekKeys || options.Offset != 0)
        {
            throw new ArgumentException("Seek scans require 1 to 32 ordering keys and a zero offset.", nameof(options));
        }

        var separator = options.Filters.Count == 0 ? " WHERE " : Conjunction;
        if (options.After is { } after)
        {
            _ = sql.Append(separator);
            AppendBound(sql, dialect, relation, keys, after, true, parameters);
            separator = Conjunction;
        }

        if (options.Before is { } before)
        {
            _ = sql.Append(separator);
            AppendBound(sql, dialect, relation, keys, before, false, parameters);
        }

        return parameters;
    }

    /// <summary>Nests equality prefixes once per key so command size grows linearly.</summary>
    /// <param name="sql">Command buffer.</param>
    /// <param name="dialect">Provider syntax.</param>
    /// <param name="relation">Quoted table.</param>
    /// <param name="keys">Sort order.</param>
    /// <param name="values">Boundary tuple.</param>
    /// <param name="after">Whether to select later rows.</param>
    /// <param name="parameters">Bound parameters.</param>
    /// <exception cref="ArgumentException">The boundary has the wrong arity.</exception>
    private static void AppendBound(
        StringBuilder sql,
        RelationalDialect dialect,
        string relation,
        IReadOnlyList<RelationalOrder> keys,
        IReadOnlyList<object?> values,
        bool after,
        Dictionary<string, object?> parameters)
    {
        var count = keys.Count;
        if (values.Count != count)
        {
            throw new ArgumentException("Supply exactly one boundary value per ordering key.", nameof(values));
        }

        var names = after ? SeekNames.After : SeekNames.Before;
        for (var index = 0; index < count; index++)
        {
            var key = keys[index];
            ArgumentNullException.ThrowIfNull(key);
            var column = Quote(dialect, key.Column);
            var greater = after != key.Descending;
            var includeNull = greater == (dialect == RelationalDialect.PostgreSql);
            var value = values[index];
            var parameter = CompareKey(sql, (relation, column), value, greater, includeNull, names[index], parameters);
            if (index + 1 < count)
            {
                _ = sql.Append(" OR (").Append(relation).Append('.').Append(column).Append(parameter is null ? " IS NULL" : " = ").Append(parameter).Append(Conjunction);
            }
        }

        _ = sql.Append(')', count + count - 1);
    }

    /// <summary>Writes a strict comparison including the provider's null placement.</summary>
    /// <param name="sql">Command text.</param>
    /// <param name="key">Quoted table and column names.</param>
    /// <param name="value">Boundary value.</param>
    /// <param name="greater">Use greater-than comparison.</param>
    /// <param name="includeNull">Whether null is on the selected side.</param>
    /// <param name="name">Parameter identifier.</param>
    /// <param name="parameters">Bindings.</param>
    /// <returns>The parameter or null for a null boundary.</returns>
    private static string? CompareKey(
        StringBuilder sql,
        (string Table, string Column) key,
        object? value,
        bool greater,
        bool includeNull,
        string name,
        Dictionary<string, object?> parameters)
    {
        var (relation, column) = key;
        string? parameter = null;
        _ = sql.Append('(');
        if (value is null or DBNull)
        {
            _ = includeNull ? sql.Append("1 = 0") : sql.Append(relation).Append('.').Append(column).Append(" IS NOT NULL");
        }
        else
        {
            parameter = name;
            parameters.Add(parameter, value);
            _ = sql.Append(relation).Append('.').Append(column).Append(greater ? " > " : " < ").Append(parameter);
            if (includeNull)
            {
                _ = sql.Append(" OR ").Append(relation).Append('.').Append(column).Append(" IS NULL");
            }
        }

        return parameter;
    }

    /// <summary>Reuses the finite set of binding names across pages without retaining caller data.</summary>
    private static class SeekNames
    {
        /// <summary>Lower-bound placeholders in ordinal order.</summary>
        internal static readonly string[] After = Create("@after");

        /// <summary>Upper-bound placeholders in ordinal order.</summary>
        internal static readonly string[] Before = Create("@before");

        /// <summary>Builds culture-independent provider parameter names.</summary>
        /// <param name="prefix">Bound-specific prefix.</param>
        /// <returns>One name per supported key position.</returns>
        private static string[] Create(string prefix)
        {
            var names = new string[MaximumSeekKeys];
            for (var index = 0; index < names.Length; index++)
            {
                names[index] = string.Create(CultureInfo.InvariantCulture, $"{prefix}{index}");
            }

            return names;
        }
    }
}
