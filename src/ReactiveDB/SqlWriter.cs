// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.RegularExpressions;
using Row = System.Collections.Generic.IReadOnlyDictionary<string, object?>;

namespace ReactiveDB;

/// <summary>Binds one mutation to a typed staging table and its immutable row constructor.</summary>
/// <typeparam name="TKey">Primary key type.</typeparam>
/// <typeparam name="TRow">Stored row type.</typeparam>
/// <param name="table">Transaction-local handle.</param>
/// <param name="columns">Readable column definitions.</param>
/// <param name="keySelector">Immutable row identity.</param>
/// <param name="factory">Optional constructor for replacement rows.</param>
internal sealed class SqlWriter<TKey, TRow>(
    Table<TKey, TRow> table,
    IReadOnlyDictionary<string, Func<TRow, object?>> columns,
    Func<TRow, TKey> keySelector,
    Func<Row, TRow>? factory)
    where TKey : notnull
{
    /// <summary>Resolves one statement against the transaction's current snapshot.</summary>
    /// <param name="command">Parsed write.</param>
    /// <param name="transaction">Source catalog.</param>
    /// <param name="token">Statement cancellation.</param>
    /// <returns>Number of rows affected.</returns>
    internal async ValueTask<long> ExecuteAsync(Match command, DatabaseTransaction transaction, CancellationToken token)
    {
        var groups = command.Groups;
        if (groups["input"].Success)
        {
            var source = transaction.BindSql(groups["input"].Value, token);
            return await InsertAsync(groups, source, token).ConfigureAwait(false);
        }

        var bindings = new Dictionary<string, Func<TRow, object?>>(columns, StringComparer.OrdinalIgnoreCase);
        var name = groups[nameof(table)].Value;
        foreach (var column in columns)
        {
            bindings.Add($"{name}.{column.Key}", column.Value);
        }

        var filter = Filter(groups["filter"].Value, bindings);
        if (groups["set"].Success)
        {
            return await UpdateAsync(groups["set"].Value, bindings, filter, token).ConfigureAwait(false);
        }

        var before = table.Current.Rows.Count;
        _ = await table.DeleteAsync(filter, token).ConfigureAwait(false);
        return before - table.Current.Rows.Count;
    }

    /// <summary>Binds a SQL WHERE predicate against original rows.</summary>
    /// <param name="text">Optional filter expression.</param>
    /// <param name="bindings">Qualified and unqualified columns.</param>
    /// <returns>Selector accepting only SQL true.</returns>
    private static Func<TRow, bool> Filter(string text, Dictionary<string, Func<TRow, object?>> bindings)
    {
        if (text.Length == 0)
        {
            return static _ => true;
        }

        var evaluate = new SqlPredicate<TRow>(text, bindings, SqlComparison.Values).Bind();
        return row => evaluate(row) == true;
    }

    /// <summary>Resolves target names once, even when the query yields no rows.</summary>
    /// <param name="groups">Parsed insert.</param>
    /// <param name="source">Source schema.</param>
    /// <returns>Target names in source order.</returns>
    /// <exception cref="FormatException">The target list has invalid width, unknown names or duplicates.</exception>
    private string[] Targets(GroupCollection groups, string[] source)
    {
        var names = groups["names"];
        var targets = source;
        if (names.Success)
        {
            targets = names.Value.Split(',', StringSplitOptions.TrimEntries);
        }
        else if (!groups["mode"].ValueSpan.Equals("NAME", StringComparison.OrdinalIgnoreCase))
        {
            targets = [.. columns.Keys];
        }

        if (targets.Length != source.Length)
        {
            throw new FormatException("INSERT column count does not match the source.");
        }

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var target in targets)
        {
            if (!columns.ContainsKey(target) || !seen.Add(target))
            {
                throw new FormatException($"Unknown or repeated INSERT column '{target}'.");
            }
        }

        return targets;
    }

    /// <summary>Maps input positions to columns and supplies null for omitted values.</summary>
    /// <param name="row">Projected input.</param>
    /// <param name="source">Source labels.</param>
    /// <param name="targets">Target names.</param>
    /// <returns>Column values for row construction.</returns>
    private Dictionary<string, object?> Align(Row row, string[] source, string[] targets)
    {
        var values = new Dictionary<string, object?>(columns.Count, StringComparer.OrdinalIgnoreCase);
        if (targets.Length < columns.Count)
        {
            foreach (var name in columns.Keys)
            {
                values.Add(name, null);
            }
        }

        for (var index = 0; index < source.Length; index++)
        {
            values[targets[index]] = row[source[index]];
        }

        return values;
    }

    /// <summary>Buffers a finite input so conversion or constraint errors cannot partially insert rows.</summary>
    /// <param name="groups">Parsed statement.</param>
    /// <param name="source">Bound VALUES or SELECT input.</param>
    /// <param name="token">Statement cancellation.</param>
    /// <returns>Number of accepted input rows.</returns>
    private async ValueTask<long> InsertAsync(GroupCollection groups, SqlResult source, CancellationToken token)
    {
        var conflict = groups["conflict"].Value;
        var batch = await BufferAsync(groups, source, conflict, token).ConfigureAwait(false);
        _ = conflict.Equals("REPLACE", StringComparison.OrdinalIgnoreCase)
            ? await table.UpsertAsync(batch, token).ConfigureAwait(false)
            : await table.InsertAsync(batch, token).ConfigureAwait(false);
        return batch.Count;
    }

    /// <summary>Finishes reading and disposing the source before any table mutation.</summary>
    /// <param name="groups">Parsed insert.</param>
    /// <param name="source">Bound query.</param>
    /// <param name="conflict">Conflict mode.</param>
    /// <param name="token">Statement cancellation.</param>
    /// <returns>Accepted rows in input order.</returns>
    private async ValueTask<List<TRow>> BufferAsync(GroupCollection groups, SqlResult source, string conflict, CancellationToken token)
    {
        var create = RequireFactory();
        var targets = Targets(groups, source.Names);
        var direct = targets.Length == columns.Count && source.Names.AsSpan().SequenceEqual(targets);
        var seen = conflict.Equals("IGNORE", StringComparison.OrdinalIgnoreCase) ? new HashSet<TKey>() : null;
        var batch = new List<TRow>();
        await using var cursor = source.Rows.GetAsyncEnumerator(token);
        while (await cursor.MoveNextAsync().ConfigureAwait(false))
        {
            token.ThrowIfCancellationRequested();
            var row = create(direct ? cursor.Current : Align(cursor.Current, source.Names, targets));
            if (seen is not null)
            {
                var key = keySelector(row);
                if (table.Current.Rows.ContainsKey(key) || !seen.Add(key))
                {
                    continue;
                }
            }

            batch.Add(row);
        }

        return batch;
    }

    /// <summary>Compiles assignments against the old row before applying them together.</summary>
    /// <param name="text">SET clause.</param>
    /// <param name="bindings">Input columns.</param>
    /// <param name="filter">Bound WHERE predicate.</param>
    /// <param name="token">Statement cancellation.</param>
    /// <returns>Number of rows matched.</returns>
    /// <exception cref="FormatException">Missing, unknown or duplicate assignment.</exception>
    private async ValueTask<long> UpdateAsync(string text, Dictionary<string, Func<TRow, object?>> bindings, Func<TRow, bool> filter, CancellationToken token)
    {
        var create = RequireFactory();
        var assignments = new Dictionary<string, Func<TRow, object?>>(StringComparer.OrdinalIgnoreCase);
        foreach (var item in SqlGrammar.Split(text))
        {
            var equals = item.IndexOf('=');
            if (equals < 0)
            {
                throw new FormatException("Expected a column assignment.");
            }

            var name = item[..equals].Trim();
            if (!columns.ContainsKey(name) || !assignments.TryAdd(name, new SqlExpression<TRow>(item[(equals + 1)..], bindings).Bind()))
            {
                throw new FormatException($"Unknown or repeated UPDATE column '{name}'.");
            }
        }

        var projection = new (string Name, Func<TRow, object?> Read)[columns.Count];
        var position = 0;
        foreach (var (name, read) in columns)
        {
            projection[position] = (name, assignments.GetValueOrDefault(name, read));
            position++;
        }

        long count = 0;
        _ = await table.UpdateAsync(filter, Replace, token).ConfigureAwait(false);
        return count;

        TRow Replace(TRow original)
        {
            var values = new Dictionary<string, object?>(columns.Count, StringComparer.OrdinalIgnoreCase);
            foreach (var (name, read) in projection)
            {
                values.Add(name, read(original));
            }

            count++;
            return create(values);
        }
    }

    /// <summary>Checks construction support before reading any data.</summary>
    /// <returns>The configured row constructor.</returns>
    /// <exception cref="InvalidOperationException">No factory was configured.</exception>
    private Func<Row, TRow> RequireFactory() => factory ?? throw new InvalidOperationException("Register WithRowFactory before inserting or updating SQL rows.");
}
