// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text;
using ReactiveDB.UI.State;

namespace ReactiveDB.UI.Data.Links;

/// <summary>Runs shared operations on the database that offers them.</summary>
internal static class LinkRunner
{
    /// <summary>Starts a new line because a statement can end with a comment.</summary>
    private const string Separator = "\n;\n";

    /// <summary>Characters for the columns of all operations in the list. Even when each needs six bytes, names and descriptions fit beside them.</summary>
    private const int ColumnSpace = LinkProtocol.MaximumAnswer / 8;

    /// <summary>Runs an operation completely.</summary>
    /// <param name="session">Shared database. Its rules for writers and read-only files apply.</param>
    /// <param name="operation">Operation.</param>
    /// <param name="cancellationToken">Stops the operation. A command that has not finished changes nothing.</param>
    /// <returns>The answer.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static Task<LinkAnswer> RunAsync(IDataSession session, SharedOperation operation, CancellationToken cancellationToken) =>
        operation.IsCommand ? ChangeAsync(session, operation.Sql, cancellationToken) : ReadAsync(session, operation, cancellationToken);

    /// <summary>Writes the reserved list of operations.</summary>
    /// <param name="operations">Operations that the client can run.</param>
    /// <param name="snapshots">Whether the host supports live query results.</param>
    /// <returns>The answer.</returns>
    internal static async Task<LinkAnswer> ListAsync(SharedOperation[] operations, bool snapshots = false)
    {
        string[] names = ["name", "kind", "description", "rows", "columns", "snapshots"];
        await using var writer = new LinkRowWriter();
        var space = ColumnSpace;
        foreach (var operation in operations)
        {
            var kind = operation.IsCommand ? "command" : "query";
            var rows = operation.IsCommand ? (object?)null : operation.Rows;
            var columns = LinkColumns.Write(operation.Columns);
            if (columns?.Length > space)
            {
                // Without its types a query still works, and a list that is too large would hide every operation.
                columns = null;
            }

            space -= columns?.Length ?? 0;
            writer.Add(names, [operation.Name, kind, operation.Description.Length == 0 ? null : operation.Description, rows, columns, snapshots && !operation.IsCommand]);
        }

        return new(writer.Complete(), operations.Length, false);
    }

    /// <summary>Finds out how many rows a command would change, and undoes it.</summary>
    /// <param name="session">Shared database.</param>
    /// <param name="sql">Command.</param>
    /// <param name="cancellationToken">Stops and undoes the command.</param>
    /// <returns>Rows that would change.</returns>
    /// <exception cref="InvalidOperationException">The command contains a statement that cannot be undone. Nothing was run.</exception>
    internal static async Task<long> TryAsync(IDataSession session, string sql, CancellationToken cancellationToken)
    {
        var statements = Statements(sql);
        if (statements.Find(LinkCheck.IsPermanent) is { } permanent)
        {
            throw new InvalidOperationException($"This command cannot be tested, because nothing can undo '{permanent}'. It runs for the first time when a client asks for it.");
        }

        long affected = 0;
        await using var channel = session.OpenChannel();
        await foreach (var result in channel.ExecuteAsync(Script(statements, "ROLLBACK"), ExecutionOptions.Everything, cancellationToken).ConfigureAwait(false))
        {
            affected += await CountAsync(result.Rows, result.Affected, cancellationToken).ConfigureAwait(false);
        }

        return affected;
    }

    /// <summary>Reads the statements of a command that succeed or fail together.</summary>
    /// <param name="sql">Command.</param>
    /// <returns>The statements without BEGIN and COMMIT.</returns>
    /// <exception cref="InvalidOperationException">The command ends its transaction early.</exception>
    private static List<string> Statements(string sql) =>
        LinkCheck.Body(sql) ?? throw new InvalidOperationException("This command starts or ends a transaction in the middle. Change it, so that it changes everything or nothing.");

    /// <summary>Joins statements to one transaction.</summary>
    /// <param name="statements">Statements.</param>
    /// <param name="end">Statement that keeps or undoes the changes.</param>
    /// <returns>The script.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static string Script(List<string> statements, string end) => string.Join(Separator, (string[])["BEGIN", .. statements, end]);

    /// <summary>Runs a query and writes its rows.</summary>
    /// <param name="session">Shared database.</param>
    /// <param name="operation">Query.</param>
    /// <param name="cancellationToken">Stops the query.</param>
    /// <returns>The answer.</returns>
    /// <exception cref="InvalidOperationException">The statement returns no rows.</exception>
    private static async Task<LinkAnswer> ReadAsync(IDataSession session, SharedOperation operation, CancellationToken cancellationToken)
    {
        using var busy = MemoryTrim.Shared.BeginQuery();
        await using var channel = session.OpenChannel();
        await using var results = channel.ExecuteAsync(operation.Sql, new(operation.Rows + 1), cancellationToken).GetAsyncEnumerator(cancellationToken);
        if (!await results.MoveNextAsync().ConfigureAwait(false) || results.Current.Rows is not { } rows)
        {
            throw new InvalidOperationException("This operation returns no rows. Share it as a command.");
        }

        await using var writer = new LinkRowWriter();
        var count = 0;
        await foreach (var row in rows.Rows.WithCancellation(cancellationToken).ConfigureAwait(false))
        {
            if (count == operation.Rows)
            {
                return new(writer.Complete(), count, true);
            }

            writer.Add(rows.Columns.Current, row);
            count++;
        }

        return new(writer.Complete(), count, false);
    }

    /// <summary>Runs a command. Several statements succeed or fail together.</summary>
    /// <param name="session">Shared database.</param>
    /// <param name="sql">Command.</param>
    /// <param name="cancellationToken">Stops and undoes the command.</param>
    /// <returns>The answer.</returns>
    private static async Task<LinkAnswer> ChangeAsync(IDataSession session, string sql, CancellationToken cancellationToken)
    {
        var statements = Statements(sql);
        var result = await session.ExecuteAsync(statements.Count > 1 ? Script(statements, "COMMIT") : sql, cancellationToken).ConfigureAwait(false);
        var affected = await CountAsync(result.Rows, result.Affected, cancellationToken).ConfigureAwait(false);
        return new(Encoding.UTF8.GetBytes(affected.ToString(CultureInfo.InvariantCulture)), affected, false);
    }

    /// <summary>Counts the rows that a statement changed. Statements with RETURNING change them while their rows are read.</summary>
    /// <param name="rows">Returned rows, or null.</param>
    /// <param name="affected">Changed rows of a statement without rows.</param>
    /// <param name="cancellationToken">Stops reading.</param>
    /// <returns>Number of rows.</returns>
    private static async Task<long> CountAsync(ResultSet? rows, long affected, CancellationToken cancellationToken) =>
        rows is null ? affected : await rows.Rows.LongCountAsync(cancellationToken).ConfigureAwait(false);
}
