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

    /// <summary>Comments of columns by schema, table and column of the source.</summary>
    private IReadOnlyDictionary<(string Schema, string Table, string Column), string> _comments = new Dictionary<(string Schema, string Table, string Column), string>();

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
        var views = CreateViews();
        var types = await ReadTypesAsync(cancellationToken).ConfigureAwait(false);
        await ReadCommentsAsync(cancellationToken).ConfigureAwait(false);
        await WriteHeaderAsync().ConfigureAwait(false);
        if (NeedsPragma)
        {
            await WriteAsync("PRAGMA foreign_keys = OFF;\n").ConfigureAwait(false);
        }

        if (options.HasDrops && _plan.CanDrop)
        {
            await WriteDropsAsync().ConfigureAwait(false);
        }

        await WriteSequencesAsync(types, cancellationToken).ConfigureAwait(false);
        for (var index = 0; index < _plan.Tables.Count; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            await WriteTableAsync(_plan.Tables[index], (double)index / _plan.Tables.Count, progress, cancellationToken).ConfigureAwait(false);
        }

        const string incomplete = "Relations between tables that refer to each other. They fail if a row refers to one that this script leaves out.";
        await WriteStepsAsync(LimitedTables == 0 ? "Relations between tables" : incomplete, late).ConfigureAwait(false);
        await WriteViewsAsync(views).ConfigureAwait(false);
        await WriteTriggersAsync().ConfigureAwait(false);
        if (NeedsPragma)
        {
            await WriteAsync("\nPRAGMA foreign_keys = ON;\n").ConfigureAwait(false);
        }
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

    /// <summary>Adds IF NOT EXISTS to a statement that creates a schema, where the target knows it.</summary>
    /// <param name="sql">CREATE statement.</param>
    /// <returns>A statement that succeeds when the schema exists.</returns>
    private string IfMissing(string sql) => IsSqlServer
        ? sql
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

    /// <summary>Reads the comments of columns, or notes that the script does not store them. MySQL has them in the statement that creates the table.</summary>
    /// <param name="cancellationToken">Stops the query.</param>
    /// <returns>Completion of the read.</returns>
    private async Task ReadCommentsAsync(CancellationToken cancellationToken)
    {
        _comments = await ColumnComments.ReadAsync(session, cancellationToken).ConfigureAwait(false);
        foreach (var table in _plan.Tables)
        {
            if (options.Target != SqlDialects.PostgreSql && options.Target != SqlDialects.MySql && HasComments(table.Stored))
            {
                _plan.Note($"{table.Stored.Item.Name}: the comments of its columns are not written.");
            }
        }
    }

    /// <summary>Reports whether a column of a table has a comment.</summary>
    /// <param name="table">Table of the source.</param>
    /// <returns>Whether there is one.</returns>
    private bool HasComments(TableModel table)
    {
        foreach (var column in table.Columns)
        {
            if (CommentOf(table, column) is not null)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Finds the comment of a column.</summary>
    /// <param name="table">Table of the source.</param>
    /// <param name="column">Column of the source.</param>
    /// <returns>The comment, or null.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private string? CommentOf(TableModel table, ColumnModel column) => _comments.GetValueOrDefault((table.Item.Schema ?? string.Empty, table.Item.Name, column.Name));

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
    /// <returns>Completion of the write.</returns>
    private async Task WriteDropsAsync()
    {
        var steps = new List<DesignStep>();
        for (var index = _plan.Views.Count - 1; index >= 0 && _plan.IsSame; index--)
        {
            Add(_plan.Views[index].Item);
        }

        if (IsSqlServer)
        {
            AddCircles(steps);
        }

        for (var index = _plan.Tables.Count - 1; index >= 0; index--)
        {
            Add(_plan.Tables[index].Written.Item);
        }

        foreach (var sequence in _plan.Sequences)
        {
            Add(sequence.Item);
        }

        foreach (var (_, _, sequence) in _plan.NewSequences)
        {
            Add(sequence);
        }

        var hasSwitch = _plan.Circular.Count != 0 && options.Target == SqlDialects.MySql;
        if (hasSwitch)
        {
            steps.Insert(0, new("SET FOREIGN_KEY_CHECKS = 0", string.Empty));
            steps.Add(new("SET FOREIGN_KEY_CHECKS = 1", string.Empty));
        }

        await WriteStepsAsync("Remove existing entries", steps).ConfigureAwait(false);

        void Add(CatalogItem item)
        {
            var needsCascade = options.Target == SqlDialects.PostgreSql && _plan.Circular.Contains(options.Target.Relation(item));
            var sql = IfExists(options.Target.Drop(item).Sql);
            steps.Add(new(needsCascade ? $"{sql} CASCADE" : sql, string.Empty));
        }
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

    /// <summary>Writes schemas, types, sequences and functions, which tables can need.</summary>
    /// <param name="types">Statements that create types.</param>
    /// <param name="cancellationToken">Stops the work.</param>
    /// <returns>Completion of the write.</returns>
    private async Task WriteSequencesAsync(List<DesignStep> types, CancellationToken cancellationToken)
    {
        var steps = new List<DesignStep>();
        foreach (var schema in _plan.Schemas())
        {
            steps.Add(new(IfMissing(options.Target.Create(new SchemaObject(new(CatalogKind.Schema, schema)))[0].Sql), string.Empty));
        }

        await WriteStepsAsync("Schemas", steps).ConfigureAwait(false);
        await WriteStepsAsync("Types", types).ConfigureAwait(false);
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
        foreach (var routine in _plan.Routines)
        {
            var text = routine.Definition is null ? $"The code of {routine.Item.Name} is hidden by the source." : $"Function {routine.Item.Name}";
            await WriteAsync($"\n{Comment(text)}").ConfigureAwait(false);
            await WriteBatchAsync(routine.Definition).ConfigureAwait(false);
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

        if (!string.IsNullOrWhiteSpace(comment))
        {
            await WriteCommentAsync(item, comment).ConfigureAwait(false);
        }

        await WriteColumnCommentsAsync(table).ConfigureAwait(false);
        if (!options.HasRows || RowScript.Columns(table.Written).Count == 0)
        {
            return;
        }

        var reported = new Progress<long>(count => progress.Report(new($"{item.Name}: {WorkProgress.Rows(count).Text}", fraction)));
        await WriteRowsAsync(table, reported, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Stores the comment of a table where the target can do that.</summary>
    /// <param name="item">Table.</param>
    /// <param name="comment">Comment.</param>
    /// <returns>Completion of the write.</returns>
    private async Task WriteCommentAsync(CatalogItem item, string comment)
    {
        var (relation, text) = (options.Target.Relation(item), options.Target.Literal(comment));
        if (options.Target == SqlDialects.PostgreSql)
        {
            await WriteAsync($"COMMENT ON TABLE {relation} IS {text};\n").ConfigureAwait(false);
        }
        else if (options.Target == SqlDialects.MySql)
        {
            await WriteAsync($"ALTER TABLE {relation} COMMENT = {text};\n").ConfigureAwait(false);
        }
    }

    /// <summary>Stores the comments of columns in PostgreSQL, which needs a statement for each.</summary>
    /// <param name="table">Table.</param>
    /// <returns>Completion of the write.</returns>
    private async Task WriteColumnCommentsAsync(ScriptTable table)
    {
        if (options.Target != SqlDialects.PostgreSql)
        {
            return;
        }

        for (var index = 0; index < table.Written.Columns.Count; index++)
        {
            if (CommentOf(table.Stored, table.Stored.Columns[index]) is not { } comment)
            {
                continue;
            }

            var column = $"{options.Target.Relation(table.Written.Item)}.{options.Target.Column(table.Written.Columns[index].Name)}";
            await WriteAsync($"COMMENT ON COLUMN {column} IS {options.Target.Literal(comment)};\n").ConfigureAwait(false);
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

    /// <summary>Writes the statements that create the views.</summary>
    /// <returns>Views with their statements, or null for one that is only written as a comment.</returns>
    private List<(TableModel View, string? Sql)> CreateViews()
    {
        var views = new List<(TableModel View, string? Sql)>(_plan.Views.Count);
        foreach (var view in _plan.Views)
        {
            var steps = _plan.IsSame ? _plan.Try(view.Item, () => options.Target.Create(view)) : [];
            views.Add((view, steps is [var step] ? step.Sql : null));
        }

        return views;
    }

    /// <summary>Writes the views, or their queries as comments when they cannot be created.</summary>
    /// <param name="views">Views with their statements.</param>
    /// <returns>Completion of the write.</returns>
    private async Task WriteViewsAsync(List<(TableModel View, string? Sql)> views)
    {
        foreach (var (view, sql) in views)
        {
            var text = sql is null ? $"View {view.Item.Name} in {session.Adapter}:\n{view.Definition?.Trim() ?? "The source hides its query."}" : $"View {view.Item.Name}";
            await WriteAsync($"\n{Comment(text)}").ConfigureAwait(false);
            await WriteBatchAsync(sql).ConfigureAwait(false);
        }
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
