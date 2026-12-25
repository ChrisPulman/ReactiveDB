// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;

namespace ReactiveDB.UI.Data.Charts.Plans;

/// <summary>Asks a source how it answers a query.</summary>
internal static class PlanReader
{
    /// <summary>Message for a statement without a plan.</summary>
    private const string NoPlan = "The server returned no plan.";

    /// <summary>Determines whether a source can explain a statement.</summary>
    /// <param name="session">Source.</param>
    /// <param name="sql">Statement.</param>
    /// <returns><see langword="true"/> for one query that changes nothing.</returns>
    internal static bool Applies(IDataSession? session, string? sql) =>
        session is NativeSession or FileSession or ProviderSession && !string.IsNullOrWhiteSpace(sql) && SafeQuery.Applies(session, sql) && !IsPlan(sql);

    /// <summary>Reads the plan of a query with warnings and advice.</summary>
    /// <param name="session">Source.</param>
    /// <param name="sql">Query.</param>
    /// <param name="isMeasured">Whether to run the query and measure every step.</param>
    /// <param name="cancellationToken">Stops the query.</param>
    /// <returns>The plan.</returns>
    internal static async Task<PlanResult> ReadAsync(IDataSession session, string sql, bool isMeasured, CancellationToken cancellationToken)
    {
        var statement = SafeQuery.Statement(sql);
        var plan = session is ProviderSession server
            ? await ServerAsync(server, statement, isMeasured, cancellationToken).ConfigureAwait(false)
            : await EngineAsync(session, statement, isMeasured, cancellationToken).ConfigureAwait(false);
        plan = plan with { IsMeasured = isMeasured };
        return plan with { Findings = await PlanReview.FindAsync(session, statement, plan, cancellationToken).ConfigureAwait(false) };
    }

    /// <summary>Reads the plan of the query that repeats while an application watches a SQLite table.</summary>
    /// <param name="session">SQLite database.</param>
    /// <param name="relation">Table or view.</param>
    /// <param name="cancellationToken">Stops the query.</param>
    /// <returns>The plan of a read of the first rows in key order.</returns>
    internal static async Task<PlanResult> LiveAsync(ProviderSession session, CatalogItem relation, CancellationToken cancellationToken)
    {
        const int limit = 1000;
        var table = await session.DescribeAsync(relation, cancellationToken).ConfigureAwait(false);
        var order = new List<RelationalOrder>();
        foreach (var column in table.RowKey)
        {
            order.Add(new(column, false));
        }

        var rows = new List<(long Id, long Parent, string Text)>();
        var options = new RelationalScan { OrderBy = order, Limit = limit };
        await foreach (var row in SqliteLive.ExplainScanAsync(session.Database, relation.Name, relation.Schema ?? "main", options, cancellationToken).ConfigureAwait(false))
        {
            rows.Add((Whole(row["id"]), Whole(row["parent"]), Text(row["detail"])));
        }

        return SqlitePlan.Read(rows) with
        {
            Note = order.Count == 0 ? "The table has no key, so the rows are read in no order." : $"This is the repeated query of SqliteLive for the first {limit:N0} rows in key order.",
        };
    }

    /// <summary>Determines whether a statement already asks for a plan or a description.</summary>
    /// <param name="sql">Statement.</param>
    /// <returns><see langword="true"/> for EXPLAIN, SHOW and similar statements.</returns>
    private static bool IsPlan(string sql)
    {
        var words = new SqlWords(sql);
        return words.MoveNext() && words.Current.ToString().ToUpperInvariant() is "EXPLAIN" or "SHOW" or "DESCRIBE" or "DESC" or "PRAGMA";
    }

    /// <summary>Asks the engine of ReactiveDB.</summary>
    /// <param name="session">Database or data file.</param>
    /// <param name="sql">Query without a semicolon.</param>
    /// <param name="isMeasured">Whether to run the query.</param>
    /// <param name="cancellationToken">Stops the query.</param>
    /// <returns>The plan.</returns>
    private static async Task<PlanResult> EngineAsync(IDataSession session, string sql, bool isMeasured, CancellationToken cancellationToken)
    {
        // The engine explains only statements that start with SELECT.
        var query = sql.StartsWith("SELECT", StringComparison.OrdinalIgnoreCase) ? sql : $"SELECT * FROM ({sql}\n) AS q";
        var rows = new List<(string Key, string Value)>();
        await foreach (var row in ChartSource.ReadAsync(session, $"EXPLAIN {(isMeasured ? "ANALYZE " : string.Empty)}{query}", cancellationToken).ConfigureAwait(false))
        {
            rows.Add((Text(row[0]), Text(row[1])));
        }

        return NativePlan.Read(rows, PlanTables.Find(sql));
    }

    /// <summary>Asks a relational database.</summary>
    /// <param name="session">Database.</param>
    /// <param name="sql">Query without a semicolon.</param>
    /// <param name="isMeasured">Whether to run the query.</param>
    /// <param name="cancellationToken">Stops the query.</param>
    /// <returns>The plan.</returns>
    private static async Task<PlanResult> ServerAsync(ProviderSession session, string sql, bool isMeasured, CancellationToken cancellationToken)
    {
        if (session.Provider == ProviderDialect.Sqlite)
        {
            return await SqliteAsync(session, sql, isMeasured, cancellationToken).ConfigureAwait(false);
        }

        if (session.Provider == ProviderDialect.SqlServer)
        {
            return isMeasured
                ? await MeasuredAsync(session, sql, cancellationToken).ConfigureAwait(false)
                : await SqlServerAsync(session, sql, cancellationToken).ConfigureAwait(false);
        }

        if (session.Provider == ProviderDialect.PostgreSql)
        {
            return PostgreSqlPlan.Read(await ProtectedAsync(session, $"EXPLAIN (VERBOSE, FORMAT JSON{(isMeasured ? ", ANALYZE" : string.Empty)}) {sql}", cancellationToken).ConfigureAwait(false));
        }

        return (isMeasured, session.IsMariaDb) switch
        {
            (false, _) => MySqlPlan.Read(await ProtectedAsync(session, $"EXPLAIN FORMAT=JSON {sql}", cancellationToken).ConfigureAwait(false)),
            (_, true) => MySqlPlan.Read(await ProtectedAsync(session, $"ANALYZE FORMAT=JSON {sql}", cancellationToken).ConfigureAwait(false)),
            _ => MySqlTreePlan.Read(await ProtectedAsync(session, $"EXPLAIN ANALYZE {sql}", cancellationToken).ConfigureAwait(false)),
        };
    }

    /// <summary>Reads the text of a plan on a connection that refuses changes, because a measured query runs and can call functions.</summary>
    /// <param name="session">Database.</param>
    /// <param name="sql">Statement.</param>
    /// <param name="cancellationToken">Stops the statement.</param>
    /// <returns>The text. Some servers divide it into several rows.</returns>
    private static async Task<string> ProtectedAsync(ProviderSession session, string sql, CancellationToken cancellationToken)
    {
        var channel = session.OpenChannel();
        await using var lifetime = channel.ConfigureAwait(false);
        await SafeQuery.ProtectAsync(session, channel, cancellationToken).ConfigureAwait(false);
        var (_, rows) = await RowsAsync(channel, sql, cancellationToken).ConfigureAwait(false);
        return string.Join('\n', rows.ConvertAll(static row => Text(row[0])));
    }

    /// <summary>Asks SQLite, which reports no numbers. A measured plan also runs the query and counts the tables that are read completely.</summary>
    /// <param name="session">Database.</param>
    /// <param name="sql">Query without a semicolon.</param>
    /// <param name="isMeasured">Whether to run the query.</param>
    /// <param name="cancellationToken">Stops the query.</param>
    /// <returns>The plan.</returns>
    private static async Task<PlanResult> SqliteAsync(ProviderSession session, string sql, bool isMeasured, CancellationToken cancellationToken)
    {
        // SQLite explains with the tables and indexes that the connection already knows. A read makes it notice newer ones.
        var (_, steps) = await SecondAsync(session, "SELECT count(*) FROM sqlite_master", $"EXPLAIN QUERY PLAN {sql}", cancellationToken).ConfigureAwait(false);
        var rows = steps.ConvertAll(static row => (Whole(row[0]), Whole(row[1]), Text(row[^1])));
        var plan = SqlitePlan.Read(rows);
        if (!isMeasured)
        {
            return plan with { Note = "SQLite does not estimate rows. Measure the query to see how many rows it reads and how long it takes." };
        }

        var started = TimeProvider.System.GetTimestamp();
        var returned = 0L;
        await foreach (var _ in session.RowsAsync(sql, null, cancellationToken).ConfigureAwait(false))
        {
            returned++;
        }

        var elapsed = TimeProvider.System.GetElapsedTime(started).TotalMilliseconds;
        return plan with
        {
            Nodes = await CountAsync(session, sql, plan.Nodes, cancellationToken).ConfigureAwait(false),
            Returned = returned,
            Milliseconds = elapsed,
            Note = "SQLite measures only the whole query, not its steps.",
        };
    }

    /// <summary>Adds the size of the tables that are read completely.</summary>
    /// <param name="session">Database.</param>
    /// <param name="sql">Query.</param>
    /// <param name="nodes">Steps.</param>
    /// <param name="cancellationToken">Stops the count.</param>
    /// <returns>The steps with the number of rows.</returns>
    private static async Task<IReadOnlyList<PlanNode>> CountAsync(ProviderSession session, string sql, IReadOnlyList<PlanNode> nodes, CancellationToken cancellationToken)
    {
        var tables = PlanTables.Find(sql);
        var result = new List<PlanNode>(nodes.Count);
        foreach (var node in nodes)
        {
            var table = node.Step is PlanStep.Scan ? tables.Find(entry => entry.Alias.Equals(node.Table, StringComparison.OrdinalIgnoreCase)) : null;
            double? rows = null;
            if (table is not null)
            {
                var name = session.Dialect.Relation(new(CatalogKind.Table, table.Name, table.Schema));
                await foreach (var row in session.RowsAsync($"SELECT count(*) FROM {name}", null, cancellationToken).ConfigureAwait(false))
                {
                    rows = Whole(row[0]);
                }
            }

            result.Add(node with { Read = rows, Children = await CountAsync(session, sql, node.Children, cancellationToken).ConfigureAwait(false) });
        }

        return result;
    }

    /// <summary>Asks SQL Server on one connection, because the request for a plan belongs to the connection.</summary>
    /// <param name="session">Database.</param>
    /// <param name="sql">Query without a semicolon.</param>
    /// <param name="cancellationToken">Stops the query.</param>
    /// <returns>The plan.</returns>
    private static async Task<PlanResult> SqlServerAsync(ProviderSession session, string sql, CancellationToken cancellationToken)
    {
        var (columns, rows) = await SecondAsync(session, "SET SHOWPLAN_ALL ON", sql, cancellationToken).ConfigureAwait(false);
        return rows.Count == 0 ? new([], string.Empty) { Note = NoPlan } : SqlServerPlan.Read(columns, rows);
    }

    /// <summary>Runs a query on SQL Server and reads its plan twice: as a list with the text of the steps, and as XML with their times.</summary>
    /// <param name="session">Database.</param>
    /// <param name="sql">Query without a semicolon.</param>
    /// <param name="cancellationToken">Stops the query.</param>
    /// <returns>The plan.</returns>
    private static async Task<PlanResult> MeasuredAsync(ProviderSession session, string sql, CancellationToken cancellationToken)
    {
        var channel = session.OpenChannel();
        await using var lifetime = channel.ConfigureAwait(false);
        _ = await RowsAsync(channel, "SET STATISTICS PROFILE ON; SET STATISTICS XML ON", cancellationToken).ConfigureAwait(false);
        (string[] Columns, List<object?[]> Rows) steps = ([], []);
        var (xml, returned, elapsed) = (string.Empty, -1L, 0.0);
        var started = TimeProvider.System.GetTimestamp();
        await foreach (var result in channel.ExecuteAsync(sql, ExecutionOptions.Everything, cancellationToken).ConfigureAwait(false))
        {
            if (result.Rows is not { } set)
            {
                continue;
            }

            if (returned < 0)
            {
                // The rows of the query come first. Only their number is of interest.
                returned = 0;
                await foreach (var _ in set.Rows.WithCancellation(cancellationToken).ConfigureAwait(false))
                {
                    returned++;
                }

                elapsed = TimeProvider.System.GetElapsedTime(started).TotalMilliseconds;
                continue;
            }

            var rows = new List<object?[]>();
            await foreach (var row in set.Rows.WithCancellation(cancellationToken).ConfigureAwait(false))
            {
                rows.Add(row);
            }

            if (rows is [[string text]])
            {
                xml = text;
            }
            else
            {
                steps = (set.Columns.Current, rows);
            }
        }

        return steps.Rows.Count == 0 || xml.Length == 0
            ? new([], string.Empty) { Note = NoPlan }
            : SqlServerPlan.Read(steps.Columns, steps.Rows, SqlServerCounter.Parse(xml)) with { Returned = returned, Milliseconds = elapsed };
    }

    /// <summary>Runs two statements on one connection.</summary>
    /// <param name="session">Database.</param>
    /// <param name="first">Statement whose rows are not needed.</param>
    /// <param name="second">Statement with the wanted rows.</param>
    /// <param name="cancellationToken">Stops the statements.</param>
    /// <returns>Column names and rows of the second statement.</returns>
    private static async Task<(string[] Columns, List<object?[]> Rows)> SecondAsync(ProviderSession session, string first, string second, CancellationToken cancellationToken)
    {
        var channel = session.OpenChannel();
        await using var lifetime = channel.ConfigureAwait(false);
        _ = await RowsAsync(channel, first, cancellationToken).ConfigureAwait(false);
        return await RowsAsync(channel, second, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Reads the first result of a statement.</summary>
    /// <param name="channel">Connection.</param>
    /// <param name="sql">Statement.</param>
    /// <param name="cancellationToken">Stops the statement.</param>
    /// <returns>Column names and rows, which are empty without a result.</returns>
    private static async Task<(string[] Columns, List<object?[]> Rows)> RowsAsync(IQueryChannel channel, string sql, CancellationToken cancellationToken)
    {
        var rows = new List<object?[]>();
        string[] columns = [];
        await foreach (var result in channel.ExecuteAsync(sql, ExecutionOptions.Everything, cancellationToken).ConfigureAwait(false))
        {
            if (result.Rows is not { } set || columns.Length != 0)
            {
                continue;
            }

            await foreach (var row in set.Rows.WithCancellation(cancellationToken).ConfigureAwait(false))
            {
                rows.Add(row);
            }

            columns = set.Columns.Current;
        }

        return (columns, rows);
    }

    /// <summary>Reads a value as text.</summary>
    /// <param name="value">Value.</param>
    /// <returns>The text.</returns>
    private static string Text(object? value) => Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty;

    /// <summary>Reads a number.</summary>
    /// <param name="value">Number of any type.</param>
    /// <returns>The number.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static long Whole(object? value) => Convert.ToInt64(value ?? 0, CultureInfo.InvariantCulture);
}
