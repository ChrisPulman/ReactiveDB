// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.State.Design;

/// <summary>Creates, finds and removes the full-text index that a ReactiveDB table can have.</summary>
internal static class FullTextIndex
{
    /// <summary>Text of the error for a table without an index.</summary>
    private const string Missing = "No full-text index";

    /// <summary>Writes the step that creates or replaces the index.</summary>
    /// <param name="table">Table.</param>
    /// <param name="key">Column that identifies a row.</param>
    /// <param name="columns">Columns with the text.</param>
    /// <param name="options">How words are read.</param>
    /// <returns>The step.</returns>
    internal static DesignStep Create(CatalogItem table, string key, IReadOnlyList<string> columns, FullTextOptions options)
    {
        var fields = SqlList.Join(columns, SqlName.Literal);
        return new(
            $"PRAGMA create_fts_index({SqlName.Literal(table.Name)}, {SqlName.Literal(key)}, {fields}{options.Write()})",
            $"Create the word search of {table.Name} on {string.Join(", ", columns)}");
    }

    /// <summary>Writes the step that removes the index.</summary>
    /// <param name="table">Table.</param>
    /// <returns>The step.</returns>
    internal static DesignStep Drop(CatalogItem table) => new($"PRAGMA drop_fts_index({SqlName.Literal(table.Name)})", $"Delete the word search of {table.Name}");

    /// <summary>Writes the query that finds rows, best first.</summary>
    /// <param name="table">Table.</param>
    /// <param name="key">Column that identifies a row.</param>
    /// <param name="words">Words to find.</param>
    /// <returns>The query.</returns>
    internal static string Search(CatalogItem table, string key, string words) =>
        $"""
        SELECT * FROM (
          SELECT *, {Match(table, NativeNames.Column(key), SqlName.Literal(words))} AS score
          FROM {NativeNames.Relation(table)}
        ) AS found
        WHERE score IS NOT NULL
        ORDER BY score DESC
        """;

    /// <summary>Reports whether a table can have the index.</summary>
    /// <param name="session">Source.</param>
    /// <param name="item">Table, or null.</param>
    /// <returns>Whether it is an ordinary table of the main schema.</returns>
    internal static bool Fits(IDataSession session, CatalogItem? item) =>
        session is NativeSession && item is { Kind: CatalogKind.Table, IsReadOnly: false, Database: null, Schema: null or NativeReader.MainSchema } && System.Text.Ascii.IsValid(item.Name);

    /// <summary>Reports whether a table has the index.</summary>
    /// <param name="session">Source.</param>
    /// <param name="table">Table.</param>
    /// <param name="cancellationToken">Cancels the work.</param>
    /// <returns>Whether words can be searched.</returns>
    internal static async Task<bool> ExistsAsync(NativeSession session, CatalogItem table, CancellationToken cancellationToken)
    {
        try
        {
            await foreach (var row in session.Snapshot.QuerySql($"SELECT {Match(table, "NULL", "'x'")} AS score", cancellationToken).ConfigureAwait(false))
            {
                _ = row;
            }

            return true;
        }
        catch (InvalidOperationException error) when (error.Message.StartsWith(Missing, StringComparison.Ordinal))
        {
            return false;
        }
    }

    /// <summary>Lists the tables that can supply ignored words.</summary>
    /// <param name="session">Source.</param>
    /// <param name="cancellationToken">Cancels the work.</param>
    /// <returns>Names of the tables of the main schema that have only one column, with text.</returns>
    internal static async Task<IReadOnlyList<string>> WordTablesAsync(NativeSession session, CancellationToken cancellationToken)
    {
        // Views have no size, and the engine reads the words only from a table.
        const string sql = """
            SELECT t.table_name, c.data_type FROM reactivedb_tables() AS t
            JOIN reactivedb_columns() AS c ON c.schema_name = t.schema_name AND c.table_name = t.table_name
            WHERE t.schema_name = 'main' AND t.column_count = 1 AND t.estimated_size IS NOT NULL
            ORDER BY t.table_name
            """;
        var names = new List<string>();
        await foreach (var row in session.Snapshot.QuerySql(sql, cancellationToken).ConfigureAwait(false))
        {
            var name = CatalogRow.Required(row, "table_name");
            if (System.Text.Ascii.IsValid(name) && NativeTypes.TryParse(CatalogRow.Required(row, "data_type"))?.Name is NativeTypes.Text)
            {
                names.Add(name);
            }
        }

        return names;
    }

    /// <summary>Tells which indexes disappear because steps write a table again.</summary>
    /// <param name="session">Source.</param>
    /// <param name="steps">Steps.</param>
    /// <param name="cancellationToken">Cancels the work.</param>
    /// <returns>A sentence, or an empty text.</returns>
    internal static async Task<string> LostAsync(IDataSession session, IReadOnlyList<DesignStep> steps, CancellationToken cancellationToken)
    {
        var names = new List<string>();
        foreach (var step in steps)
        {
            if (step.Replaces is { } table && Fits(session, table) && !names.Contains(table.Name) && await ExistsAsync((NativeSession)session, table, cancellationToken).ConfigureAwait(false))
            {
                names.Add(table.Name);
            }
        }

        return names.Count == 0 ? string.Empty : $"These steps delete the word search index of {Counts.List(names)}. Create it again afterwards.";
    }

    /// <summary>Writes the function that weighs a row.</summary>
    /// <param name="table">Table.</param>
    /// <param name="key">Key column as SQL text.</param>
    /// <param name="words">Words as SQL text.</param>
    /// <returns>The expression.</returns>
    private static string Match(CatalogItem table, string key, string words) => $"fts_main_{table.Name}.match_bm25({key}, {words})";
}
