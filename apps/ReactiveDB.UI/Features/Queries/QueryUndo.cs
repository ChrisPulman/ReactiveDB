// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Native;
using ReactiveDB.UI.Data.Schema;
using ReactiveDB.UI.State.Code;
using ReactiveDB.UI.Views;

namespace ReactiveDB.UI.Features.Queries;

/// <summary>Records the changes of an editor in the undo log of its ReactiveDB database when its statements name the changed tables.</summary>
/// <param name="session">Database.</param>
internal sealed class QueryUndo(NativeSession session)
{
    /// <summary>Most tables of one script that are recorded.</summary>
    private const int MaximumTables = 20;

    /// <summary>Longest description of a change.</summary>
    private const int DescriptionLength = 60;

    /// <summary>Tables that the open transaction or the present script changes.</summary>
    private readonly HashSet<string> _names = NativeWords.Set();

    /// <summary>Returns a function that runs a script and records its changes.</summary>
    /// <param name="view">Editor.</param>
    /// <param name="sql">Script.</param>
    /// <returns>The function.</returns>
    internal Func<Func<CancellationToken, ValueTask>, CancellationToken, ValueTask> Track(QueryView view, string sql)
    {
        // Changes of an open transaction are kept by its last statement, which does not name their tables.
        if (!view.InTransaction)
        {
            _names.Clear();
        }

        var schema = view.Schema;
        return (action, token) => RunAsync(sql, schema, action, token);
    }

    /// <summary>Describes a change.</summary>
    /// <param name="sql">Script.</param>
    /// <param name="tables">Changed tables.</param>
    /// <returns>The first words of the statement, or the tables of a longer script.</returns>
    private static string Describe(string sql, List<TableModel> tables)
    {
        var words = string.Join(' ', sql.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).TrimEnd(';');
        return words.Length <= DescriptionLength ? words : $"SQL script that changes {string.Join(", ", tables.ConvertAll(static table => table.Item.Name))}";
    }

    /// <summary>Runs a script and records its changes.</summary>
    /// <param name="sql">Script.</param>
    /// <param name="schema">Schema of the editor.</param>
    /// <param name="action">Runs the script.</param>
    /// <param name="cancellationToken">Stops the script.</param>
    /// <returns>Completion of the script.</returns>
    private async ValueTask RunAsync(string sql, string? schema, Func<CancellationToken, ValueTask> action, CancellationToken cancellationToken)
    {
        foreach (var statement in SqlScript.Split(sql))
        {
            if (_names.Count < MaximumTables && NativeStatement.ChangedTable(statement) is { } name)
            {
                _ = _names.Add(name);
            }
        }

        var tables = await ReadAsync(schema, cancellationToken).ConfigureAwait(false);
        if (tables.Count == 0)
        {
            await action(cancellationToken).ConfigureAwait(false);
            return;
        }

        await session.Undo.TrackAsync(Describe(sql, tables), tables, action, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Reads the definitions of the changed tables.</summary>
    /// <param name="schema">Schema of the editor.</param>
    /// <param name="cancellationToken">Stops the reading.</param>
    /// <returns>Definitions of the tables that exist in the database of the session.</returns>
    private async ValueTask<List<TableModel>> ReadAsync(string? schema, CancellationToken cancellationToken)
    {
        var tables = new List<TableModel>();
        if (_names.Count == 0)
        {
            return tables;
        }

        var names = await SourceNames.Of(session).ReadAsync().ConfigureAwait(false);
        foreach (var name in _names)
        {
            if (names.Find([name], schema) is { Item: { Kind: CatalogKind.Table, Database: null } item } && await DescribeAsync(item, cancellationToken).ConfigureAwait(false) is { } table)
            {
                tables.Add(table);
            }
        }

        return tables;
    }

    /// <summary>Reads the definition of a table.</summary>
    /// <param name="item">Table.</param>
    /// <param name="cancellationToken">Stops the reading.</param>
    /// <returns>The definition, or null when it cannot be read any more. The script then runs without a record and reports its own problem.</returns>
    private async ValueTask<TableModel?> DescribeAsync(CatalogItem item, CancellationToken cancellationToken)
    {
        try
        {
            return await session.DescribeAsync(item, cancellationToken).ConfigureAwait(false);
        }
        catch (InvalidOperationException error)
        {
            System.Diagnostics.Trace.TraceInformation($"The changes of {item.Name} are not recorded: {error.Message}");
            return null;
        }
    }
}
