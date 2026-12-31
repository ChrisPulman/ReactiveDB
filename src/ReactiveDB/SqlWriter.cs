// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Immutable;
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
/// <param name="keyColumns">Mapped SQL primary key columns.</param>
/// <param name="returning">Optional projection of affected rows.</param>
/// <param name="options">Optional SQL defaults, secondary key resolution and unchecked readers for unassigned columns.</param>
internal sealed partial class SqlWriter<TKey, TRow>(
    Table<TKey, TRow> table,
    OrderedDictionary<string, Func<TRow, object?>> columns,
    Func<TRow, TKey> keySelector,
    Func<Row, TRow>? factory,
    ImmutableHashSet<string> keyColumns,
    SqlReturning<TRow>? returning,
    (Row? Defaults, ISqlConflict<TKey, TRow>? Secondary, ImmutableHashSet<string>? Generated, IReadOnlyDictionary<string, Func<TRow, object?>>? Stored) options = default)
    where TKey : notnull
{
    /// <summary>Conflict assignment capture.</summary>
    private const string Change = "change";

    /// <summary>Columns omitted from implicit input mappings and forbidden as assignment targets.</summary>
    private readonly ImmutableHashSet<string> _generated = options.Generated ?? ImmutableHashSet<string>.Empty;

    /// <summary>Resolves one statement against the transaction's current snapshot.</summary>
    /// <param name="command">Parsed write.</param>
    /// <param name="context">Source catalog.</param>
    /// <param name="token">Statement cancellation.</param>
    /// <returns>Number of rows affected.</returns>
    internal ValueTask<long> ExecuteAsync(Match command, SqlWriteContext context, CancellationToken token)
    {
        var groups = command.Groups;
        if (groups["input"].Success)
        {
            var source = Source(groups, context, token);
            return InsertAsync(groups, source, context.Transaction.Started, token);
        }

        var name = SqlProjection.Source(command, false);
        var bindings = Bindings(name, command.Value, context.Transaction);
        SqlClock.MapWrite(command.Value, context.Transaction.Started, bindings);

        if (groups["merge"].Success)
        {
            return MergeIntoAsync(groups["merge"].Value, name, bindings, context, token);
        }

        var input = SqlMutationInput.Parse(groups);
        var join = input.Source.Length == 0 ? null : new SqlMutationJoin<TRow>(name, input.Bind(context, token), bindings);
        if (SqlNesting.Nested.IsMatch(input.Condition) || SqlNesting.Nested.IsMatch(input.Assignments))
        {
            var scope = context.Scope ?? context.Transaction.WriteScope(command.Value, token);
            return NestedAsync(command, input, bindings, join, scope, token);
        }

        var filter = Filter(input.Condition, bindings);
        return join is null
            ? ApplyAsync(filter, Rewrite(input.Assignments, bindings, name), 1, token)
            : JoinedAsync(join, (input, name, filter), bindings, token);
    }

    /// <summary>Binds a SQL WHERE predicate against original rows.</summary>
    /// <typeparam name="T">Row or conflict pair.</typeparam>
    /// <param name="text">Optional filter expression.</param>
    /// <param name="bindings">Qualified and unqualified columns.</param>
    /// <returns>Selector accepting only SQL true.</returns>
    private static Func<T, bool> Filter<T>(string text, Dictionary<string, Func<T, object?>> bindings)
    {
        if (text.Length == 0)
        {
            return static _ => true;
        }

        var evaluate = new SqlPredicate<T>(text, bindings, SqlComparison.Values).Bind();
        return row => evaluate(row) == true;
    }

    /// <summary>Records the original value of each row that a delete selects.</summary>
    /// <param name="filter">Bound predicate.</param>
    /// <param name="returning">Destination of the original rows.</param>
    /// <returns>Recording predicate.</returns>
    private static Func<TRow, bool> Captured(Func<TRow, bool> filter, SqlReturning<TRow> returning) => row =>
    {
        if (!filter(row))
        {
            return false;
        }

        returning.Add(row);
        return true;
    };

    /// <summary>Binds each column by its plain and its qualified name.</summary>
    /// <param name="name">Target name.</param>
    /// <param name="sql">Mutation text used to select extension bindings.</param>
    /// <param name="transaction">Owning transaction.</param>
    /// <returns>New bindings, with room for one more of the connection.</returns>
    private Dictionary<string, Func<TRow, object?>> Bindings(string name, string sql, DatabaseTransaction transaction)
    {
        const int names = 2;
        var bindings = new Dictionary<string, Func<TRow, object?>>((columns.Count * names) + 1, StringComparer.OrdinalIgnoreCase);
        foreach (var (column, read) in columns)
        {
            bindings.Add(column, read);
            bindings.Add($"{name}.{column}", read);
        }

        if (SqlPermissionContext.Current is null)
        {
            transaction.Basis.Extensions?.Capture()?.For(sql)?.Map(bindings);
        }

        return bindings;
    }

    /// <summary>Selects and changes rows that match another input.</summary>
    /// <param name="join">Bound source.</param>
    /// <param name="statement">Parsed clauses, target name and predicate.</param>
    /// <param name="bindings">Qualified and unqualified columns.</param>
    /// <param name="token">Statement cancellation.</param>
    /// <returns>Affected row count.</returns>
    private async ValueTask<long> JoinedAsync(
        SqlMutationJoin<TRow> join,
        (SqlMutationInput Input, string Name, Func<TRow, bool> Filter) statement,
        Dictionary<string, Func<TRow, object?>> bindings,
        CancellationToken token)
    {
        var filter = await join.MatchAsync(statement.Input.Condition, columns, statement.Filter, token).ConfigureAwait(false);
        return await ApplyAsync(filter, Rewrite(statement.Input.Assignments, bindings, statement.Name), join.Candidates, token).ConfigureAwait(false);
    }

    /// <summary>Binds the assignments of an update.</summary>
    /// <param name="assignments">Update expressions, empty for a delete.</param>
    /// <param name="bindings">Qualified and unqualified columns.</param>
    /// <param name="name">Target name.</param>
    /// <returns>Row replacement, or null for a delete.</returns>
    private Func<TRow, TRow>? Rewrite(string assignments, Dictionary<string, Func<TRow, object?>> bindings, string name) =>
        assignments.Length == 0 ? null : Replacement(assignments, bindings, name, static row => row);

    /// <summary>Changes the selected rows. A mutation that visits at least one scan batch runs on the thread pool.</summary>
    /// <param name="filter">Bound predicate.</param>
    /// <param name="replace">Row replacement, or null for a delete.</param>
    /// <param name="candidates">Source rows that the predicate can visit for one target row.</param>
    /// <param name="token">Statement cancellation.</param>
    /// <returns>Affected row count.</returns>
    private ValueTask<long> ApplyAsync(Func<TRow, bool> filter, Func<TRow, TRow>? replace, int candidates, CancellationToken token) =>
        (long)table.Current.Rows.Count * candidates < AsyncWork.ScanBatch
            ? new(Apply(filter, replace, token))
            : new(Task.Factory.StartNew(
                static state =>
                {
                    // The work has no asynchronous step, so one work item is smaller than a continuation of this statement.
                    var work = (Work)state!;
                    return work.Writer.Apply(work.Filter, work.Replace, work.Token);
                },
                new Work(this, filter, replace, token),
                token,
                TaskCreationOptions.DenyChildAttach,
                TaskScheduler.Default));

    /// <summary>Changes the selected rows on the current thread.</summary>
    /// <param name="filter">Bound predicate.</param>
    /// <param name="replace">Row replacement, or null for a delete.</param>
    /// <param name="token">Statement cancellation.</param>
    /// <returns>Affected row count.</returns>
    private long Apply(Func<TRow, bool> filter, Func<TRow, TRow>? replace, CancellationToken token) =>
        replace is null ? Delete(filter, token) : Update(replace, filter, token);

    /// <summary>Deletes selected rows and captures original values.</summary>
    /// <param name="filter">Bound predicate.</param>
    /// <param name="token">Statement cancellation.</param>
    /// <returns>Deleted row count.</returns>
    private long Delete(Func<TRow, bool> filter, CancellationToken token)
    {
        var before = table.Current.Rows.Count;
        _ = table.Delete(returning is null ? filter : Captured(filter, returning), token);
        return before - table.Current.Rows.Count;
    }

    /// <summary>Chooses a target-aware VALUES parser for SQL-defined tables.</summary>
    /// <param name="groups">Insertion clauses.</param>
    /// <param name="context">Source catalog.</param>
    /// <param name="token">Statement cancellation.</param>
    /// <returns>Bound input rows.</returns>
    private SqlResult Source(GroupCollection groups, SqlWriteContext context, CancellationToken token)
    {
        if (groups["defaultRow"].Success)
        {
            return DefaultRow(groups);
        }

        var input = groups["input"].Value;
        return options.Defaults is not null && SqlConstants.Insert(input, context, token) is { } values
            ? values
            : context.BindSql(input, token, positional: !groups["mode"].ValueSpan.Equals("NAME", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Supplies a single row of declared defaults.</summary>
    /// <param name="groups">Parsed insert.</param>
    /// <returns>All mapped default values.</returns>
    /// <exception cref="FormatException">Missing SQL schema or explicit target mapping.</exception>
    private SqlResult DefaultRow(GroupCollection groups)
    {
        if (options.Defaults is null || groups["names"].Success || groups["mode"].Success)
        {
            throw new FormatException("DEFAULT VALUES requires an SQL table without an explicit column list or mapping mode.");
        }

        return new(WritableNames(), new[] { options.Defaults }.ToAsyncEnumerable());
    }

    /// <summary>Preserves declaration order while excluding computed input fields.</summary>
    /// <returns>Names accepted by positional insert and update mappings.</returns>
    private string[] WritableNames()
    {
        if (_generated.IsEmpty)
        {
            return [.. columns.Keys];
        }

        var names = new List<string>(columns.Count - _generated.Count);
        foreach (var name in columns.Keys)
        {
            if (!_generated.Contains(name))
            {
                names.Add(name);
            }
        }

        return names.ToArray();
    }

    /// <summary>Resolves target names once, even when the query yields no rows.</summary>
    /// <param name="groups">Parsed insert.</param>
    /// <param name="source">Source schema.</param>
    /// <param name="byName">Whether shorthand maps names when no mode is specified.</param>
    /// <returns>Target names in source order.</returns>
    /// <exception cref="FormatException">The target list has invalid width, unknown names or duplicates.</exception>
    private string[] Targets(GroupCollection groups, string[] source, bool byName = false)
    {
        var names = groups["names"];
        var targets = source;
        if (names.Success)
        {
            targets = names.Value.Split(',', StringSplitOptions.TrimEntries);
        }
        else if (groups["mode"].Success ? !groups["mode"].ValueSpan.Equals("NAME", StringComparison.OrdinalIgnoreCase) : !byName)
        {
            targets = WritableNames();
        }

        if (targets.Length != source.Length)
        {
            throw new FormatException("INSERT column count does not match the source.");
        }

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var target in targets)
        {
            if (_generated.Contains(target))
            {
                throw new FormatException($"Generated column '{SqlQuotedNames.Decode(target)}' cannot be an INSERT target.");
            }

            if (!columns.ContainsKey(target) || !seen.Add(target))
            {
                throw new FormatException($"Unknown or repeated INSERT column '{SqlQuotedNames.Decode(target)}'.");
            }
        }

        return targets;
    }

    /// <summary>Maps input positions to columns, reusing storage for internal SQL constructors.</summary>
    /// <param name="row">Projected input.</param>
    /// <param name="source">Internal lookup keys in source projection order.</param>
    /// <param name="targets">Target names.</param>
    /// <param name="buffer">Reusable storage when the constructor cannot retain its input.</param>
    /// <returns>Column values for row construction.</returns>
    private Dictionary<string, object?> Align(Row row, string[] source, string[] targets, Dictionary<string, object?>? buffer)
    {
        var values = buffer ?? new Dictionary<string, object?>(columns.Count, StringComparer.OrdinalIgnoreCase);
        if (values.Count == 0 && targets.Length < columns.Count)
        {
            foreach (var name in columns.Keys)
            {
                values.Add(name, options.Defaults?[name]);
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
    /// <param name="started">Transaction start.</param>
    /// <param name="token">Statement cancellation.</param>
    /// <returns>Number of accepted input rows.</returns>
    private async ValueTask<long> InsertAsync(GroupCollection groups, SqlResult source, SqlTransactionContext? started, CancellationToken token)
    {
        var conflict = groups["conflict"].Value;
        var skip = groups["skip"].Success;
        var update = groups[Change].Success;
        if (skip || update)
        {
            ValidateTarget(groups["target"], conflict);
        }

        var ignore = skip || conflict.Equals("IGNORE", StringComparison.OrdinalIgnoreCase);
        var batch = await BufferAsync(groups, source, ignore, token).ConfigureAwait(false);
        if (update)
        {
            return Merge(groups, batch, started, token);
        }

        var replace = conflict.Equals("REPLACE", StringComparison.OrdinalIgnoreCase);
        if (replace && options.Secondary is not null)
        {
            return table.Merge(batch, options.Secondary.Resolve, static _ => true, static pair => pair.Proposed, returning, token);
        }

        returning?.AddBatch(batch, token);
        _ = replace
            ? await table.UpsertAsync(batch, token).ConfigureAwait(false)
            : await table.InsertAsync(batch, token).ConfigureAwait(false);
        return batch.Count;
    }

    /// <summary>Finishes reading and disposing the source before any table mutation.</summary>
    /// <param name="groups">Parsed insert.</param>
    /// <param name="source">Bound query.</param>
    /// <param name="ignore">Skip existing and repeated keys.</param>
    /// <param name="token">Statement cancellation.</param>
    /// <returns>Accepted rows in input order.</returns>
    private async ValueTask<List<TRow>> BufferAsync(GroupCollection groups, SqlResult source, bool ignore, CancellationToken token)
    {
        var create = RequireFactory();
        if (source.Rows is SqlDeferred pending)
        {
            source = await pending.ResolveAsync(token).ConfigureAwait(false);
        }

        var targets = Targets(groups, source.Names);
        var direct = targets.Length == columns.Count && source.Names.AsSpan().SequenceEqual(targets);
        var seen = options.Secondary is null && (ignore || groups[Change].Success) ? new HashSet<TKey>() : null;
        Dictionary<string, object?>? buffer = null;
        var batch = new List<TRow>();
        var departure = new AsyncWork.Departure(AsyncWork.ScanBatch);
        await using var cursor = source.Rows.GetAsyncEnumerator(token);
        while (await cursor.MoveNextAsync().ConfigureAwait(false))
        {
            token.ThrowIfCancellationRequested();

            // The rest of a long statement, including its index updates, runs on the thread pool.
            await departure.Visit(token);
            var input = cursor.Current;
            if (!direct)
            {
                var aligned = Align(input, source.Names, targets, buffer);
                if (options.Defaults is not null)
                {
                    buffer = aligned;
                }

                input = aligned;
            }

            var row = create(input);
            if (Accepted(row, seen, ignore))
            {
                batch.Add(row);
            }
        }

        return batch;
    }

    /// <summary>Checks whether a proposal survives duplicate handling.</summary>
    /// <param name="row">Proposed values.</param>
    /// <param name="seen">Primary keys reserved within this input.</param>
    /// <param name="ignore">Skip stored primary keys.</param>
    /// <returns>Whether to process the row.</returns>
    private bool Accepted(TRow row, HashSet<TKey>? seen, bool ignore)
    {
        if (seen is null)
        {
            return options.Secondary?.Accept(row) ?? true;
        }

        var key = keySelector(row);
        return (!ignore || !table.Current.Rows.ContainsKey(key)) && seen.Add(key);
    }

    /// <summary>Compiles assignments against the old row before applying them together.</summary>
    /// <param name="replace">Bound transformation.</param>
    /// <param name="filter">Bound WHERE predicate.</param>
    /// <param name="token">Statement cancellation.</param>
    /// <returns>Number of rows matched.</returns>
    /// <exception cref="FormatException">Missing, unknown or duplicate assignment.</exception>
    private long Update(Func<TRow, TRow> replace, Func<TRow, bool> filter, CancellationToken token)
    {
        long count = 0;
        _ = table.Update(filter, Replace, token);
        return count;

        TRow Replace(TRow original)
        {
            var updated = replace(original);
            returning?.Add(updated);
            count++;
            return updated;
        }
    }

    /// <summary>Rejects ambiguous modes and conflict targets other than the declared primary key.</summary>
    /// <param name="target">Optional column list.</param>
    /// <param name="conflict">Prefix conflict action.</param>
    /// <exception cref="FormatException">Invalid conflict clause.</exception>
    private void ValidateTarget(Group target, string conflict)
    {
        if (conflict.Length != 0)
        {
            throw new FormatException("Specify only one conflict action.");
        }

        if (!target.Success || options.Secondary is not null)
        {
            return;
        }

        var names = target.Value.Split(',', StringSplitOptions.TrimEntries);
        if (names.Length != keyColumns.Count || !keyColumns.SetEquals(names))
        {
            throw new FormatException($"The conflict target '{SqlQuotedNames.Decode(target.Value)}' must match the primary key registered with WithKeyColumn.");
        }
    }

    /// <summary>Binds the original and excluded namespaces once per statement.</summary>
    /// <param name="groups">Conflict action.</param>
    /// <param name="batch">Converted input rows.</param>
    /// <param name="started">Transaction start.</param>
    /// <param name="token">Statement cancellation.</param>
    /// <returns>Inserted and updated row count.</returns>
    private long Merge(GroupCollection groups, List<TRow> batch, SqlTransactionContext? started, CancellationToken token)
    {
        var bindings = new Dictionary<string, Func<(TRow Stored, TRow Proposed), object?>>(StringComparer.OrdinalIgnoreCase);
        var alias = groups["alias"];
        var target = alias.Success ? alias.Value : groups[nameof(table)].Value;
        foreach (var (name, read) in columns)
        {
            bindings.Add(name, pair => read(pair.Stored));
            bindings.Add($"{target}.{name}", bindings[name]);
            bindings[$"excluded.{name}"] = pair => read(pair.Proposed);
        }

        SqlClock.MapWrite(groups[0].Value, started, bindings);
        var filter = Filter(groups["condition"].Value, bindings);
        var replace = Replacement(groups[Change].Value, bindings, target, static pair => pair.Stored);
        return table.Merge(batch, options.Secondary is null ? keySelector : options.Secondary.Resolve, filter, replace, returning, token);
    }

    /// <summary>Builds a complete replacement from simultaneous assignments.</summary>
    /// <typeparam name="T">Original row or conflict pair.</typeparam>
    /// <param name="text">SET expressions.</param>
    /// <param name="bindings">Input selectors.</param>
    /// <param name="target">Target correlation name for fields shared by both sources.</param>
    /// <param name="stored">Selects the row being replaced.</param>
    /// <returns>Row constructor with bound expressions.</returns>
    /// <exception cref="FormatException">Invalid assignment.</exception>
    private Func<T, TRow> Replacement<T>(string text, Dictionary<string, Func<T, object?>> bindings, string target, Func<T, TRow> stored)
    {
        var create = RequireFactory();
        var assignments = new Dictionary<string, Func<T, object?>>(StringComparer.OrdinalIgnoreCase);
        foreach (var item in SqlGrammar.Split(text))
        {
            var equals = item.IndexOf('=');
            if (equals < 0)
            {
                throw new FormatException("Expected a column assignment.");
            }

            var name = item[..equals].Trim();
            if (_generated.Contains(name))
            {
                throw new FormatException($"Generated column '{SqlQuotedNames.Decode(name)}' cannot be an UPDATE target.");
            }

            if (!columns.ContainsKey(name) || !assignments.TryAdd(name, Assignment(item[(equals + 1)..], bindings)))
            {
                throw new FormatException($"Unknown or repeated UPDATE column '{SqlQuotedNames.Decode(name)}'.");
            }
        }

        var projection = new (string Name, Func<T, object?> Read)[columns.Count - _generated.Count];
        var position = 0;
        foreach (var name in columns.Keys)
        {
            if (_generated.Contains(name))
            {
                continue;
            }

            projection[position] = (name, assignments.GetValueOrDefault(name) ?? Original(name));
            position++;
        }

        return original =>
        {
            var values = new Dictionary<string, object?>(columns.Count, StringComparer.OrdinalIgnoreCase);
            foreach (var (name, read) in projection)
            {
                values.Add(name, read(original));
            }

            return create(values);
        };

        Func<T, object?> Original(string name)
        {
            if (options.Stored?.GetValueOrDefault(name) is { } raw)
            {
                return row => raw(stored(row));
            }

            return bindings.TryGetValue(name, out var read) ? read : bindings[$"{target}.{name}"];
        }
    }

    /// <summary>Binds a deferred field or a regular update expression.</summary>
    /// <typeparam name="T">Original row or conflict pair.</typeparam>
    /// <param name="text">Right-hand expression.</param>
    /// <param name="bindings">Available columns.</param>
    /// <returns>Evaluation function.</returns>
    /// <exception cref="FormatException">Unexpected input after a field.</exception>
    private Func<T, object?> Assignment<T>(string text, Dictionary<string, Func<T, object?>> bindings)
    {
        var remaining = text.AsSpan().Trim();
        if (options.Defaults is null || SqlWriteValue.Read(ref remaining) is not { } field)
        {
            return new SqlExpression<T>(text, bindings).Bind();
        }

        return remaining.IsEmpty ? _ => field : throw new FormatException("Expected a complete default or sequence assignment.");
    }

    /// <summary>Checks construction support before reading any data.</summary>
    /// <returns>The configured row constructor.</returns>
    /// <exception cref="InvalidOperationException">No factory was configured.</exception>
    private Func<Row, TRow> RequireFactory() => factory ?? throw new InvalidOperationException("Register WithRowFactory before inserting or updating SQL rows.");

    /// <summary>One mutation for the thread pool.</summary>
    /// <param name="Writer">Statement owner.</param>
    /// <param name="Filter">Bound predicate.</param>
    /// <param name="Replace">Row replacement, or null for a delete.</param>
    /// <param name="Token">Statement cancellation.</param>
    private sealed record Work(SqlWriter<TKey, TRow> Writer, Func<TRow, bool> Filter, Func<TRow, TRow>? Replace, CancellationToken Token);
}
