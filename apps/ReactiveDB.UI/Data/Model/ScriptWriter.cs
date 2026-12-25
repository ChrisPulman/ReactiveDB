// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using ReactiveDB.UI.Data.Schema;
using ReactiveDB.UI.State;

namespace ReactiveDB.UI.Data.Model;

/// <summary>Writes the statements that create a database, schema or table again, optionally with its rows.</summary>
/// <param name="session">Source.</param>
/// <param name="contents">Definitions of the source.</param>
/// <param name="options">What the script contains.</param>
/// <param name="writer">Receives the script.</param>
internal sealed class ScriptWriter(IDataSession session, ModelContents contents, ScriptOptions options, TextWriter writer)
{
    /// <summary>Statement separator that SQL Server tools need around views and routines.</summary>
    private const string BatchEnd = "GO";

    /// <summary>Words before the name in a DROP statement.</summary>
    private static readonly string[] DropWords = ["DROP", "TABLE", "VIEW", "MATERIALIZED", "FOREIGN", "SEQUENCE", "MACRO", "ROUTINE", "FUNCTION", "PROCEDURE"];

    /// <summary>Ordered definitions.</summary>
    private readonly ScriptPlan _plan = new(contents, session, options);

    /// <summary>Chooses rows that fit together, or null when the script has all rows. It exists with the first table.</summary>
    private LimitedRows? _limited;

    /// <summary>Gets the most characters of the script, for a script that is kept in memory.</summary>
    internal long LengthLimit { get; init; } = long.MaxValue;

    /// <summary>Gets what the script leaves out or changes.</summary>
    internal IReadOnlyList<string> Notes => _plan.Notes;

    /// <summary>Gets the number of written tables.</summary>
    internal int Tables => _plan.Tables.Count;

    /// <summary>Gets the number of written rows.</summary>
    internal long Rows { get; private set; }

    /// <summary>Gets the number of tables that have more rows than the script.</summary>
    internal int LimitedTables { get; private set; }

    /// <summary>Gets the number of written characters.</summary>
    internal long Length { get; private set; }

    /// <summary>Gets a value indicating whether the script belongs to SQL Server.</summary>
    private bool IsSqlServer => options.Target == SqlDialects.SqlServer;

    /// <summary>Gets a value indicating whether SQLite checks references while the script runs.</summary>
    private bool NeedsPragma => options.Target == SqlDialects.Sqlite && (options.HasDrops || options.HasRows);

    /// <summary>Writes the script.</summary>
    /// <param name="progress">Receives the present table and its rows.</param>
    /// <param name="cancellationToken">Stops the work.</param>
    /// <returns>Completion of the script.</returns>
    /// <exception cref="InputException">The script is too long to be kept in memory.</exception>
    internal async Task WriteAsync(IProgress<WorkProgress> progress, CancellationToken cancellationToken)
    {
        // Every definition is converted first, because the beginning of the script tells what is missing.
        var late = LateReferences();
        var entries = CreateEntries();
        var types = await ReadTypesAsync(cancellationToken).ConfigureAwait(false);
        NoteComments();
        await WriteHeaderAsync().ConfigureAwait(false);
        if (NeedsPragma)
        {
            await WriteAsync("PRAGMA foreign_keys = OFF;\n").ConfigureAwait(false);
        }

        if (options.HasDrops && _plan.CanDrop)
        {
            await WriteDropsAsync(entries).ConfigureAwait(false);
        }

        await WriteSequencesAsync(types, cancellationToken).ConfigureAwait(false);
        for (var index = 0; index < _plan.Tables.Count; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            await WriteTableAsync(_plan.Tables[index], (double)index / _plan.Tables.Count, progress, cancellationToken).ConfigureAwait(false);
        }

        const string incomplete = "Relations between tables that refer to each other. They fail if a row refers to one that this script leaves out.";
        await WriteStepsAsync(LimitedTables == 0 ? "Relations between tables" : incomplete, late).ConfigureAwait(false);
        await WriteEntriesAsync(entries).ConfigureAwait(false);
        await WriteTriggersAsync().ConfigureAwait(false);
        if (NeedsPragma)
        {
            await WriteAsync("\nPRAGMA foreign_keys = ON;\n").ConfigureAwait(false);
        }
    }

    /// <summary>Reports whether a column of a table has a comment.</summary>
    /// <param name="table">Table of the source.</param>
    /// <returns>Whether there is one.</returns>
    private static bool HasComments(TableModel table)
    {
        foreach (var column in table.Columns)
        {
            if (!string.IsNullOrWhiteSpace(column.Comment))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Adds IF EXISTS to a statement that removes an entry.</summary>
    /// <param name="sql">DROP statement.</param>
    /// <returns>A statement that also succeeds when the entry is missing.</returns>
    private static string IfExists(string sql)
    {
        var tokens = new SqlTokens(sql);
        var isKind = true;
        while (isKind)
        {
            isKind = tokens.MoveNext() && Array.Exists(DropWords, tokens.Current.ToString().Equals);
        }

        return $"{sql[..tokens.Start]}IF EXISTS {sql[tokens.Start..]}";
    }

    /// <summary>Writes text as a comment.</summary>
    /// <param name="text">Text with any number of lines.</param>
    /// <returns>The comment.</returns>
    private static string Comment(string text) => $"-- {text.ReplaceLineEndings("\n-- ")}\n";

    /// <summary>Selects a bound of a sequence that differs from the default.</summary>
    /// <param name="value">Stored bound.</param>
    /// <param name="usual">Bounds that need no option.</param>
    /// <returns>The bound, or null.</returns>
    private static long? Bound(Int128 value, params ReadOnlySpan<long> usual) => value > long.MaxValue || value < long.MinValue || usual.Contains((long)value) ? null : (long)value;

    /// <summary>Lets a statement that creates a schema also succeed when the schema exists.</summary>
    /// <param name="schema">Name of the schema.</param>
    /// <param name="sql">CREATE statement.</param>
    /// <returns>The statement.</returns>
    private string IfMissing(string schema, string sql) => IsSqlServer
        ? $"IF SCHEMA_ID({options.Target.Literal(schema)}) IS NULL {sql}"
        : sql.Replace("CREATE SCHEMA ", "CREATE SCHEMA IF NOT EXISTS ", StringComparison.Ordinal).Replace("CREATE DATABASE ", "CREATE DATABASE IF NOT EXISTS ", StringComparison.Ordinal);

    /// <summary>Writes text and checks the length.</summary>
    /// <param name="text">Text.</param>
    /// <returns>Completion of the write.</returns>
    /// <exception cref="InputException">The script is too long.</exception>
    private async Task WriteAsync(string text)
    {
        Length += text.Length;
        if (Length > LengthLimit)
        {
            throw new InputException($"The script has more than {LengthLimit.ToString("N0", CultureInfo.CurrentCulture)} characters. Save it to a file, or write fewer rows.");
        }

        await writer.WriteAsync(text).ConfigureAwait(false);
    }

    /// <summary>Writes steps below a title.</summary>
    /// <param name="title">Title.</param>
    /// <param name="steps">Steps.</param>
    /// <returns>Completion of the write.</returns>
    private async Task WriteStepsAsync(string title, IReadOnlyList<DesignStep> steps)
    {
        if (steps.Count == 0)
        {
            return;
        }

        await WriteAsync($"\n{Comment(title)}").ConfigureAwait(false);
        foreach (var step in steps)
        {
            await WriteAsync($"{step.Sql};\n").ConfigureAwait(false);
        }
    }

    /// <summary>Reads the types that tables of the same product need.</summary>
    /// <param name="cancellationToken">Stops the query.</param>
    /// <returns>Statements that create the types.</returns>
    private async Task<List<DesignStep>> ReadTypesAsync(CancellationToken cancellationToken)
    {
        var steps = new List<DesignStep>();
        if (!_plan.IsSame)
        {
            return steps;
        }

        foreach (var (name, sql, _) in await TypeDefinitions.ReadAsync(session, contents.Tables, cancellationToken).ConfigureAwait(false))
        {
            if (sql is null)
            {
                _plan.Note($"The type {name} is not written. Create it before you run this script.");
                continue;
            }

            steps.Add(new(sql, string.Empty));
        }

        return steps;
    }

    /// <summary>Notes the comments of columns that the target cannot store.</summary>
    private void NoteComments()
    {
        if ((options.Target.Features & DialectFeatures.Comments) != 0)
        {
            return;
        }

        foreach (var table in _plan.Tables)
        {
            if (HasComments(table.Stored))
            {
                _plan.Note($"{table.Stored.Item.Name}: the comments of its columns are not written.");
            }
        }
    }

    /// <summary>Writes what the script contains and what is missing.</summary>
    /// <returns>Completion of the write.</returns>
    private async Task WriteHeaderAsync()
    {
        var time = TimeProvider.System.GetLocalNow().ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
        await WriteAsync(Comment($"{session.Name}: {contents.Describe()} for {options.TargetName}, written {time}")).ConfigureAwait(false);
        if (_plan.Notes.Count == 0)
        {
            return;
        }

        await WriteAsync(Comment("Different from the source:")).ConfigureAwait(false);
        foreach (var note in _plan.Notes)
        {
            await WriteAsync(Comment($"  {note}")).ConfigureAwait(false);
        }
    }

    /// <summary>Writes the statements that remove existing entries, in the opposite order of their creation.</summary>
    /// <param name="entries">Views and functions with their statements.</param>
    /// <returns>Completion of the write.</returns>
    private async Task WriteDropsAsync(List<(ScriptEntry Entry, string? Sql)> entries)
    {
        var steps = new List<DesignStep>();
        for (var index = entries.Count - 1; index >= 0; index--)
        {
            // The script cannot create an entry again when its statement is unknown.
            if (entries[index] is { Sql: not null } known && _plan.MustDrop(known.Entry))
            {
                steps.Add(Removal(known.Entry.Item));
            }
        }

        if (IsSqlServer)
        {
            AddCircles(steps);
        }

        foreach (var item in Existing())
        {
            steps.Add(Removal(item));
        }

        var hasSwitch = _plan.Circular.Count != 0 && options.Target == SqlDialects.MySql;
        if (hasSwitch)
        {
            steps.Insert(0, new("SET FOREIGN_KEY_CHECKS = 0", string.Empty));
            steps.Add(new("SET FOREIGN_KEY_CHECKS = 1", string.Empty));
        }

        await WriteStepsAsync("Remove existing entries", steps).ConfigureAwait(false);
    }

    /// <summary>Lists the tables, the functions that they need, and the sequences, in the order in which they can be removed.</summary>
    /// <returns>Entries to remove.</returns>
    private IEnumerable<CatalogItem> Existing()
    {
        for (var index = _plan.Tables.Count - 1; index >= 0; index--)
        {
            yield return _plan.Tables[index].Written.Item;
        }

        for (var index = _plan.Functions.Count - 1; index >= 0; index--)
        {
            if (_plan.Functions[index] is { Definition: not null, CanReplace: false } function)
            {
                yield return function.Item;
            }
        }

        foreach (var sequence in _plan.Sequences)
        {
            yield return sequence.Item;
        }

        foreach (var (_, _, sequence) in _plan.NewSequences)
        {
            yield return sequence;
        }
    }

    /// <summary>Writes the statement that removes an entry when it exists.</summary>
    /// <param name="item">Entry.</param>
    /// <returns>The step.</returns>
    private DesignStep Removal(CatalogItem item)
    {
        var needsCascade = options.Target == SqlDialects.PostgreSql && _plan.Circular.Contains(options.Target.Relation(item));
        var sql = IfExists(options.Target.Drop(item).Sql);
        return new(needsCascade ? $"{sql} CASCADE" : sql, string.Empty);
    }

    /// <summary>Removes the references between tables that refer to each other, which SQL Server needs before it removes the tables.</summary>
    /// <param name="steps">Destination.</param>
    private void AddCircles(List<DesignStep> steps)
    {
        foreach (var table in _plan.Tables)
        {
            var relation = options.Target.Relation(table.Written.Item);
            foreach (var key in table.Late)
            {
                steps.Add(new($"IF OBJECT_ID({options.Target.Literal(relation)}) IS NOT NULL ALTER TABLE {relation} DROP CONSTRAINT IF EXISTS {options.Target.Declared(key.Name!)}", string.Empty));
            }
        }
    }

    /// <summary>Writes schemas, types, sequences and the functions that tables need.</summary>
    /// <param name="types">Statements that create types.</param>
    /// <param name="cancellationToken">Stops the work.</param>
    /// <returns>Completion of the write.</returns>
    private async Task WriteSequencesAsync(List<DesignStep> types, CancellationToken cancellationToken)
    {
        var steps = new List<DesignStep>();
        foreach (var schema in _plan.Schemas())
        {
            steps.Add(new(IfMissing(schema, options.Target.Create(new SchemaObject(new(CatalogKind.Schema, schema)))[0].Sql), string.Empty));
        }

        await WriteStepsAsync("Schemas", steps).ConfigureAwait(false);
        await WriteStepsAsync("Types", types).ConfigureAwait(false);
        if (IsSqlServer && types.Count != 0)
        {
            // A batch cannot use a type that it creates.
            await WriteAsync($"{BatchEnd}\n").ConfigureAwait(false);
        }

        steps.Clear();
        foreach (var sequence in _plan.Sequences)
        {
            steps.AddRange(options.Target.Create(new SchemaObject(sequence.Item) { Sequence = Options(sequence) }));
        }

        foreach (var (table, column, sequence) in _plan.NewSequences)
        {
            var start = options.HasRows ? await NextAsync(table, column, cancellationToken).ConfigureAwait(false) : 1;
            steps.AddRange(options.Target.Create(new SchemaObject(sequence) { Sequence = new(start) }));
        }

        await WriteStepsAsync("Sequences", steps).ConfigureAwait(false);
        foreach (var function in _plan.Functions)
        {
            await WriteEntryAsync(function, function.Definition).ConfigureAwait(false);
        }
    }

    /// <summary>Reads the options of a sequence. With rows it continues where the source is.</summary>
    /// <param name="sequence">Stored sequence.</param>
    /// <returns>Options.</returns>
    private SequenceModel Options(SequenceDetails sequence)
    {
        var start = options.HasRows && sequence.Current is { } current ? current + sequence.Increment : sequence.Start;
        return new((long)start, (long)sequence.Increment, Bound(sequence.Minimum, 1, long.MinValue), Bound(sequence.Maximum, long.MaxValue, -1), sequence.Cycles);
    }

    /// <summary>Finds the number after the largest one of a column.</summary>
    /// <param name="table">Table of the source.</param>
    /// <param name="column">Column of the source.</param>
    /// <param name="cancellationToken">Stops the query.</param>
    /// <returns>The next number.</returns>
    private async Task<long> NextAsync(TableModel table, string column, CancellationToken cancellationToken)
    {
        var dialect = session.Dialect;
        var result = await session.ExecuteAsync($"SELECT max({dialect.Column(column)}) AS largest FROM {dialect.Relation(table.Item)}", cancellationToken).ConfigureAwait(false);
        var next = 1L;
        await foreach (var row in result.Rows!.Rows.ConfigureAwait(false))
        {
            next = row[0] is null ? next : Convert.ToInt64(row[0], CultureInfo.InvariantCulture) + 1;
        }

        return next;
    }

    /// <summary>Writes a table and its rows.</summary>
    /// <param name="table">Table.</param>
    /// <param name="fraction">Finished part of the script.</param>
    /// <param name="progress">Receives the number of rows.</param>
    /// <param name="cancellationToken">Stops the work.</param>
    /// <returns>Completion of the write.</returns>
    private async Task WriteTableAsync(ScriptTable table, double fraction, IProgress<WorkProgress> progress, CancellationToken cancellationToken)
    {
        var (item, comment) = (table.Written.Item, table.Stored.Comment);
        progress.Report(new(item.Name, fraction));
        await WriteStepsAsync(string.IsNullOrWhiteSpace(comment) ? $"Table {item.Name}" : $"Table {item.Name}: {comment}", table.Statements).ConfigureAwait(false);
        if (table.Statements.Count == 0)
        {
            return;
        }

        await WriteCommentsAsync(table).ConfigureAwait(false);
        if (!options.HasRows || RowScript.Columns(table.Written).Count == 0)
        {
            return;
        }

        var reported = new Progress<long>(count => progress.Report(new($"{item.Name}: {WorkProgress.Rows(count).Text}", fraction)));
        await WriteRowsAsync(table, reported, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Stores the comments of a table and its columns where the target can do that.</summary>
    /// <param name="table">Table.</param>
    /// <returns>Completion of the write.</returns>
    private async Task WriteCommentsAsync(ScriptTable table)
    {
        if ((options.Target.Features & DialectFeatures.Comments) == 0)
        {
            return;
        }

        foreach (var step in options.Target.Describe(null, table.Written))
        {
            await WriteAsync($"{step.Sql};\n").ConfigureAwait(false);
        }
    }

    /// <summary>Writes the rows of a table.</summary>
    /// <param name="table">Table.</param>
    /// <param name="progress">Receives the number of rows.</param>
    /// <param name="cancellationToken">Stops the work.</param>
    /// <returns>Completion of the write.</returns>
    private async Task WriteRowsAsync(ScriptTable table, IProgress<long> progress, CancellationToken cancellationToken)
    {
        var relation = options.Target.Relation(table.Written.Item);
        ColumnModel? numbered = null;
        foreach (var column in table.Written.Columns)
        {
            numbered = column.IsIdentity ? column : numbered;
        }

        if (numbered is not null && IsSqlServer)
        {
            await WriteAsync($"SET IDENTITY_INSERT {relation} ON;\n").ConfigureAwait(false);
        }

        await WriteSomeAsync(table, progress, cancellationToken).ConfigureAwait(false);

        if (numbered is null)
        {
            return;
        }

        if (IsSqlServer)
        {
            await WriteAsync($"SET IDENTITY_INSERT {relation} OFF;\n").ConfigureAwait(false);
        }
        else if (options.Target == SqlDialects.PostgreSql)
        {
            var name = options.Target.Column(numbered.Name);
            await WriteAsync($"SELECT setval(pg_get_serial_sequence({SqlName.Literal(relation)}, {SqlName.Literal(numbered.Name)}), max({name})) FROM {relation};\n").ConfigureAwait(false);
        }
    }

    /// <summary>Writes the chosen rows of a table.</summary>
    /// <param name="table">Table.</param>
    /// <param name="progress">Receives the number of rows.</param>
    /// <param name="cancellationToken">Stops the work.</param>
    /// <returns>Completion of the write.</returns>
    private async Task WriteSomeAsync(ScriptTable table, IProgress<long> progress, CancellationToken cancellationToken)
    {
        _limited ??= options.RowLimit is null ? null : new(_plan.Tables);
        var isCut = _limited is not null && LimitedRows.RefersToItself(table.Stored) && await CountAsync(table.Stored.Item, cancellationToken).ConfigureAwait(false) > options.RowLimit;
        var result = await session.ExecuteAsync(session.SelectSql(table.Stored.Item), cancellationToken).ConfigureAwait(false);
        var script = new RowScript(options.Target, WriteAsync);
        var (count, hasMore) = await script.WriteAsync(table.Written, result.Rows!.Rows, options.RowLimit, _limited?.Start(table.Stored, isCut), progress, cancellationToken).ConfigureAwait(false);
        _limited?.Finish(table.Stored, hasMore);
        Rows += count;
        if (!hasMore)
        {
            return;
        }

        LimitedTables++;
        await WriteAsync(Comment($"{table.Written.Item.Name} has more rows. This script has {count.ToString("N0", CultureInfo.InvariantCulture)} of them.")).ConfigureAwait(false);
    }

    /// <summary>Counts the rows of a table.</summary>
    /// <param name="table">Table of the source.</param>
    /// <param name="cancellationToken">Stops the query.</param>
    /// <returns>Number of rows.</returns>
    private async Task<long> CountAsync(CatalogItem table, CancellationToken cancellationToken)
    {
        var result = await session.ExecuteAsync($"SELECT count(*) AS total FROM {session.Dialect.Relation(table)}", cancellationToken).ConfigureAwait(false);
        var total = 0L;
        await foreach (var row in result.Rows!.Rows.ConfigureAwait(false))
        {
            total = Convert.ToInt64(row[0], CultureInfo.InvariantCulture);
        }

        return total;
    }

    /// <summary>Writes the references that wait until every table exists.</summary>
    /// <returns>Statements.</returns>
    private List<DesignStep> LateReferences()
    {
        var steps = new List<DesignStep>();
        foreach (var table in _plan.Tables)
        {
            if (table.Late.Count == 0 || table.Statements.Count == 0)
            {
                continue;
            }

            var columns = SqlList.Map(table.Written.Columns, static column => column with { Original = column.Name });
            var complete = table.Written with { Columns = columns, ForeignKeys = [.. table.Written.ForeignKeys, .. table.Late] };
            steps.AddRange(_plan.Try(table.Stored.Item, () => options.Target.Alter(table.Written, complete)));
        }

        return steps;
    }

    /// <summary>Writes the statements that create the views and functions.</summary>
    /// <returns>Entries with their statements, or null for one that is only written as a comment.</returns>
    private List<(ScriptEntry Entry, string? Sql)> CreateEntries()
    {
        var entries = new List<(ScriptEntry Entry, string? Sql)>(_plan.Entries.Count);
        foreach (var entry in _plan.Entries)
        {
            if (entry.View is not { } view)
            {
                entries.Add((entry, entry.Definition));
                continue;
            }

            var steps = _plan.IsSame ? _plan.Try(view.Item, () => options.Target.Create(view)) : [];
            entries.Add((entry, steps is [var step] ? step.Sql : null));
        }

        return entries;
    }

    /// <summary>Writes the views and functions.</summary>
    /// <param name="entries">Entries with their statements.</param>
    /// <returns>Completion of the write.</returns>
    private async Task WriteEntriesAsync(List<(ScriptEntry Entry, string? Sql)> entries)
    {
        foreach (var (entry, sql) in entries)
        {
            await WriteEntryAsync(entry, sql).ConfigureAwait(false);
        }
    }

    /// <summary>Writes a view or function, or the query of a view as a comment when it cannot be created.</summary>
    /// <param name="entry">View or function.</param>
    /// <param name="sql">Statement, or null.</param>
    /// <returns>Completion of the write.</returns>
    private async Task WriteEntryAsync(ScriptEntry entry, string? sql)
    {
        var name = entry.Item.Name;
        var missing = entry.View is null ? $"The code of {name} is hidden by the source." : $"View {name} in {session.Adapter}:\n{entry.Definition?.Trim() ?? "The source hides its query."}";
        await WriteAsync($"\n{Comment(sql is null ? missing : $"{(entry.View is null ? "Function" : "View")} {name}")}").ConfigureAwait(false);
        await WriteBatchAsync(sql).ConfigureAwait(false);
    }

    /// <summary>Writes the triggers last, so that they do not run for the rows of the script.</summary>
    /// <returns>Completion of the write.</returns>
    private async Task WriteTriggersAsync()
    {
        if (!_plan.IsSame)
        {
            return;
        }

        foreach (var table in _plan.Tables)
        {
            foreach (var trigger in table.Stored.Triggers)
            {
                await WriteAsync($"\n{Comment(trigger.Definition is null ? $"The source hides the trigger {trigger.Name}." : $"Trigger {trigger.Name}")}").ConfigureAwait(false);
                await WriteBatchAsync(trigger.Definition).ConfigureAwait(false);
            }
        }
    }

    /// <summary>Writes a statement that must be alone in its batch on SQL Server.</summary>
    /// <param name="sql">Statement, or null when it is unknown.</param>
    /// <returns>Completion of the write.</returns>
    private async Task WriteBatchAsync(string? sql)
    {
        if (string.IsNullOrWhiteSpace(sql))
        {
            return;
        }

        var text = sql.Trim().TrimEnd(';');
        await WriteAsync(IsSqlServer ? $"{BatchEnd}\n{text}\n{BatchEnd}\n" : $"{text};\n").ConfigureAwait(false);
    }
}
