// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Schema;
using ReactiveDB.UI.State;

namespace ReactiveDB.UI.Data.Charts.Plans;

/// <summary>Finds slow steps in a plan and suggests changes.</summary>
internal static class PlanReview
{
    /// <summary>Rows from which an index is worth its cost.</summary>
    private const int ManyRows = 1000;

    /// <summary>Rows from which a complete read is mentioned although the query needs every row.</summary>
    private const double LargeTable = 1_000_000;

    /// <summary>Largest share of kept rows for which an index is faster than a complete read.</summary>
    private const double SmallShare = 0.25;

    /// <summary>Factor between expected and returned rows from which statistics are probably old.</summary>
    private const double LargeError = 10;

    /// <summary>Entries of a catalog search for a table.</summary>
    private const int SearchLimit = 50;

    /// <summary>Base of the written numbers.</summary>
    private const double Base = 10;

    /// <summary>Words that follow the condition of a statement.</summary>
    private static readonly string[] Clauses = ["GROUP", "ORDER", "LIMIT", "HAVING", "UNION", "WINDOW", "QUALIFY", "OFFSET", "FETCH", "INTERSECT", "EXCEPT"];

    /// <summary>Finds warnings and advice.</summary>
    /// <param name="session">Source.</param>
    /// <param name="sql">Query.</param>
    /// <param name="plan">Plan.</param>
    /// <param name="cancellationToken">Stops reads of the catalog.</param>
    /// <returns>The findings.</returns>
    internal static async Task<List<PlanFinding>> FindAsync(IDataSession session, string sql, PlanResult plan, CancellationToken cancellationToken)
    {
        var findings = new List<PlanFinding>();
        var tables = PlanTables.Find(sql);
        PlanNode? wrong = null;
        foreach (var (node, _) in plan.Flatten())
        {
            if (node.Step is PlanStep.Scan && await ScanAsync(session, sql, tables, node, cancellationToken).ConfigureAwait(false) is { } finding)
            {
                findings.Add(finding);
            }

            if (node.UsesDisk)
            {
                findings.Add(new($"{node.Title} on the disk, because the memory for this step is too small.", true));
            }

            // The deepest wrong number causes the numbers above it.
            wrong = IsWrong(node) ? node : wrong;
        }

        if (wrong is not null)
        {
            findings.Add(await DoubtAsync(session, tables, wrong, cancellationToken).ConfigureAwait(false));
        }

        return findings;
    }

    /// <summary>Finds the condition of a statement.</summary>
    /// <param name="sql">Statement.</param>
    /// <returns>The text between WHERE and the next clause, or empty text.</returns>
    internal static string Condition(string sql)
    {
        var tokens = new SqlTokens(sql);
        var start = -1;
        while (tokens.MoveNext())
        {
            if (tokens.Depth != 0)
            {
                continue;
            }

            if (start < 0)
            {
                start = tokens.Is("WHERE") ? tokens.End : -1;
            }
            else if (tokens.Kind is SqlTokenKind.Word && IsClause(tokens.Current))
            {
                return sql[start..tokens.Start];
            }
        }

        return start < 0 ? string.Empty : sql[start..];
    }

    /// <summary>Determines whether a word ends the condition of a statement.</summary>
    /// <param name="word">Word without quotes.</param>
    /// <returns>Whether another clause starts here.</returns>
    private static bool IsClause(ReadOnlySpan<char> word)
    {
        foreach (var clause in Clauses)
        {
            if (word.Equals(clause, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Examines a complete read.</summary>
    /// <param name="session">Source.</param>
    /// <param name="sql">Query.</param>
    /// <param name="tables">Tables of the statement.</param>
    /// <param name="node">Step.</param>
    /// <param name="cancellationToken">Stops reads of the catalog.</param>
    /// <returns>The finding, or null when the read is cheap.</returns>
    private static async Task<PlanFinding?> ScanAsync(IDataSession session, string sql, List<PlanTable> tables, PlanNode node, CancellationToken cancellationToken)
    {
        // Some sources do not report the condition for the step.
        var isSearch = node.Condition is { } condition && (condition.Length != 0 || Condition(sql).Length != 0);
        TableModel? table = null;
        if (node.Examined is null)
        {
            table = await TableAsync(session, tables, node, cancellationToken).ConfigureAwait(false);
            node = node with { Read = table is null ? null : await SizeAsync(session, table, cancellationToken).ConfigureAwait(false) };
        }

        if (Scan(node, isSearch) is not { } text)
        {
            return null;
        }

        table ??= await TableAsync(session, tables, node, cancellationToken).ConfigureAwait(false);
        return isSearch ? Advise(session, sql, node, table, text) : new(text, node.Loops > 1);
    }

    /// <summary>Finds the size of a table that the plan does not report.</summary>
    /// <param name="session">Source.</param>
    /// <param name="table">Table.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>The estimate of the catalog, the exact number of a small table, or null for an unknown large number.</returns>
    private static async Task<double?> SizeAsync(IDataSession session, TableModel table, CancellationToken cancellationToken)
    {
        if (table.Item.Rows is { } known)
        {
            return known;
        }

        if (table.Columns.Count == 0)
        {
            return null;
        }

        var count = 0;
        var sql = ProfileTarget.Of(session, table).ColumnSql(table.Columns[0].Name, ManyRows);
        await foreach (var _ in ChartSource.ReadAsync(session, sql, cancellationToken).ConfigureAwait(false))
        {
            count++;
        }

        return count < ManyRows ? count : null;
    }

    /// <summary>Describes a wrong number of expected rows.</summary>
    /// <param name="session">Source.</param>
    /// <param name="tables">Tables of the statement.</param>
    /// <param name="node">Step.</param>
    /// <param name="cancellationToken">Stops reads of the catalog.</param>
    /// <returns>The finding, with advice when the step reads a table.</returns>
    private static async Task<PlanFinding> DoubtAsync(IDataSession session, List<PlanTable> tables, PlanNode node, CancellationToken cancellationToken)
    {
        var table = node.Table is null ? null : await TableAsync(session, tables, node, cancellationToken).ConfigureAwait(false);
        var text = $"\"{node.Title}\" returned {Rows(node.Returned)}, but the source expected {Rows(node.Expected)}. New statistics can lead to a better plan.";
        return new(text, true, table is { Item.Kind: CatalogKind.Table } ? new(table, []) : null);
    }

    /// <summary>Describes a complete read that costs much.</summary>
    /// <param name="node">Step.</param>
    /// <param name="isSearch">Whether the query needs only some of the rows.</param>
    /// <returns>A sentence, or null for a small table.</returns>
    private static string? Scan(PlanNode node, bool isSearch)
    {
        var name = node.Table ?? "a table";
        var read = node.Examined;
        if (node.Loops > 1)
        {
            return read >= ManyRows ? $"Reads {name} again for each of {Rows(node.Loops)}." : null;
        }

        if (!isSearch)
        {
            return read >= LargeTable ? $"{Complete(node, name)} because the query has no condition for this table." : null;
        }

        return Search(node, name);
    }

    /// <summary>Describes how many rows a complete read needs.</summary>
    /// <param name="node">Step.</param>
    /// <param name="table">Name of the table.</param>
    /// <returns>The start of a sentence with the counted number or a rounded estimate.</returns>
    private static string Complete(PlanNode node, string table)
    {
        var rows = node.Examined ?? 0;
        if (node.IsCounted || node.Returned is not null)
        {
            return $"Reads all {Rows(rows)} of {table}";
        }

        // An estimate with many digits looks like a count.
        var unit = Math.Pow(Base, Math.Floor(Math.Log10(rows)) - 1);
        return $"Reads every row of {table}, about {Math.Round(rows / unit) * unit:N0},";
    }

    /// <summary>Describes a complete read for a condition.</summary>
    /// <param name="node">Step.</param>
    /// <param name="table">Name of the table.</param>
    /// <returns>A sentence, or null for a small table.</returns>
    private static string? Search(PlanNode node, string table) => (node.Examined, node.Returned) switch
    {
        (null, _) => $"Reads every row of {table} to find the matching ones.",
        (>= ManyRows, null) => $"{Complete(node, table)} to find the matching ones.",
        (>= ManyRows, { } kept) => $"{Complete(node, table)} and keeps {kept:N0}.",
        _ => null,
    };

    /// <summary>Suggests an index for a complete read with a condition.</summary>
    /// <param name="session">Source.</param>
    /// <param name="sql">Query.</param>
    /// <param name="node">Step.</param>
    /// <param name="table">Definition of the table, or null when it is not known.</param>
    /// <param name="text">Description of the read.</param>
    /// <returns>The finding.</returns>
    private static PlanFinding Advise(IDataSession session, string sql, PlanNode node, TableModel? table, string text)
    {
        var condition = string.IsNullOrEmpty(node.Condition) ? Condition(sql) : node.Condition;
        var share = (node.Returned ?? node.Expected) / node.Read;
        if (table is not { Item.Kind: CatalogKind.Table } || share > SmallShare)
        {
            return new(text, true);
        }

        var columns = session is NativeSession ? NativeCondition.Find(condition, table) : PlanColumns.Find(condition, table, node.Table ?? table.Item.Name);
        return (columns?.Count, PlanColumns.Existing(table, columns ?? [])) switch
        {
            (null, _) => new($"{text} ReactiveDB uses an index only when every part of the condition compares a whole number, exact decimal, boolean or text column with a fixed value.", true),
            (0, _) => new(text, true),
            (_, { } existing) => new($"{text} The source did not use {existing}, although it contains the compared columns.", true, new(table, [])),

            // An index slows down a query that needs a large part of the table.
            _ when share is null => new($"{text} An index on {string.Join(", ", columns!)} helps when only a few rows match.", true, new(table, columns!)),
            _ => new($"{text} An index on {string.Join(", ", columns!)} lets the source go straight to them.", true, new(table, columns!)),
        };
    }

    /// <summary>Determines whether the expected number of rows is far from the returned one.</summary>
    /// <param name="node">Step.</param>
    /// <returns><see langword="true"/> for large differences.</returns>
    private static bool IsWrong(PlanNode node)
    {
        if (node is not { Expected: { } expected, Returned: { } returned })
        {
            return false;
        }

        expected *= node.Loops;
        return Math.Max(expected, returned) >= ManyRows && (returned > expected * LargeError || expected > Math.Max(1, returned) * LargeError);
    }

    /// <summary>Finds the definition of a table.</summary>
    /// <param name="session">Source.</param>
    /// <param name="tables">Tables of the statement.</param>
    /// <param name="node">Step that reads the table.</param>
    /// <param name="cancellationToken">Stops the search.</param>
    /// <returns>The definition, or null when the source does not know the table.</returns>
    private static async Task<TableModel?> TableAsync(IDataSession session, List<PlanTable> tables, PlanNode node, CancellationToken cancellationToken)
    {
        var table = tables.Find(entry => entry.Alias.Equals(node.Table, StringComparison.OrdinalIgnoreCase));
        if (table is null || session.Catalog is not { } catalog)
        {
            return null;
        }

        try
        {
            var schema = node.Schema ?? table.Schema ?? await CurrentAsync(session, cancellationToken).ConfigureAwait(false);
            foreach (var item in await catalog.SearchAsync(table.Name, SearchLimit, cancellationToken).ConfigureAwait(false))
            {
                if (IsSame(item, table.Name, schema))
                {
                    return await session.DescribeAsync(item, cancellationToken).ConfigureAwait(false);
                }
            }
        }
        catch (Exception) when (!cancellationToken.IsCancellationRequested)
        {
            // Advice is an addition. A plan without it is still useful.
            return null;
        }

        return null;
    }

    /// <summary>Compares an entry of the catalog with a table of the statement.</summary>
    /// <param name="item">Entry.</param>
    /// <param name="name">Table name.</param>
    /// <param name="schema">Schema, or null when it is not known.</param>
    /// <returns>Whether both are the same table.</returns>
    private static bool IsSame(CatalogItem item, string name, string? schema) =>
        item.IsRelation && item.Name.Equals(name, StringComparison.OrdinalIgnoreCase) && (schema is null || item.Schema is null || schema.Equals(item.Schema, StringComparison.OrdinalIgnoreCase));

    /// <summary>Finds the database that a name without one belongs to.</summary>
    /// <param name="session">Source.</param>
    /// <param name="cancellationToken">Stops the query.</param>
    /// <returns>The name, or null for sources that report a schema in the plan or have only one.</returns>
    private static async Task<string?> CurrentAsync(IDataSession session, CancellationToken cancellationToken)
    {
        if (session is not ProviderSession server || server.Provider != ProviderDialect.MySql)
        {
            return null;
        }

        string? name = null;
        await foreach (var row in ChartSource.ReadAsync(session, "SELECT DATABASE()", cancellationToken).ConfigureAwait(false))
        {
            name = row[0] as string;
        }

        return name;
    }

    /// <summary>Writes a number of rows.</summary>
    /// <param name="count">Number, or null.</param>
    /// <returns>Display text.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static string Rows(double? count) => StatusText.Rows((long)Math.Round(count ?? 0));
}
