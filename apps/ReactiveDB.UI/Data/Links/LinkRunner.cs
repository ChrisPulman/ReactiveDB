// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text;
using ReactiveDB.UI.Data.Native;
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

    /// <summary>Runs a query for a live result. It reads one committed state of the shared database, so its rows and their version always belong together.</summary>
    /// <param name="session">Shared database.</param>
    /// <param name="operation">Query.</param>
    /// <param name="cancellationToken">Stops the query.</param>
    /// <returns>The rows with their version.</returns>
    /// <exception cref="NotSupportedException">The query reads an attached database.</exception>
    internal static async Task<DatabaseLinkUpdate> ObserveAsync(NativeSession session, SharedOperation operation, CancellationToken cancellationToken)
    {
        if (LiveProblem(session, operation.Sql) is { } problem)
        {
            throw new NotSupportedException(problem);
        }

        using var busy = MemoryTrim.Shared.BeginQuery();
        var (result, version) = NativeRunner.ReadCommitted(session.Store, operation.Sql, operation.Rows + 1, cancellationToken);
        var answer = await WriteAsync(result.Rows!, operation.Rows, cancellationToken).ConfigureAwait(false);
        return new(version, answer.Data.ToArray());
    }

    /// <summary>Explains why the result of a query cannot be live. An attached database has versions of its own, which say nothing about the shared one.</summary>
    /// <param name="session">Shared database.</param>
    /// <param name="sql">Query.</param>
    /// <returns>The problem, or null.</returns>
    internal static string? LiveProblem(NativeSession session, string sql) => NativeNameBinder.AttachedName(sql, session.Attachments.Aliases) is { } name
        ? $"A live query can read only the shared database itself, but this one reads the attached database '{name}'. Clients can still ask for its rows."
        : null;

    /// <summary>Writes the reserved list of operations.</summary>
    /// <param name="operations">Operations that the client can run.</param>
    /// <param name="live">Shared database that supports live query results, or null.</param>
    /// <returns>The answer.</returns>
    internal static async Task<LinkAnswer> ListAsync(SharedOperation[] operations, NativeSession? live = null)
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
            writer.Add(names, [operation.Name, kind, operation.Description.Length == 0 ? null : operation.Description, rows, columns, CanBeLive(live, operation)]);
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
            await FinishAsync(result.Rows, cancellationToken).ConfigureAwait(false);
            affected += result.Affected;
        }

        return affected;
    }

    /// <summary>Reports whether clients can receive the result of an operation after every commit.</summary>
    /// <param name="session">Shared database that supports it, or null.</param>
    /// <param name="operation">Operation.</param>
    /// <returns>Whether the operation is a query that reads only this database.</returns>
    private static bool CanBeLive(NativeSession? session, SharedOperation operation) =>
        session is not null && !operation.IsCommand && LiveProblem(session, operation.Sql) is null;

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

        return await WriteAsync(rows, operation.Rows, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Writes the rows of a query.</summary>
    /// <param name="rows">Lazy rows.</param>
    /// <param name="limit">Largest number of rows in the answer.</param>
    /// <param name="cancellationToken">Stops reading.</param>
    /// <returns>The answer.</returns>
    private static async Task<LinkAnswer> WriteAsync(ResultSet rows, int limit, CancellationToken cancellationToken)
    {
        await using var writer = new LinkRowWriter();
        var count = 0;
        await foreach (var row in rows.Rows.WithCancellation(cancellationToken).ConfigureAwait(false))
        {
            if (count == limit)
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
        await FinishAsync(result.Rows, cancellationToken).ConfigureAwait(false);
        return new(Encoding.UTF8.GetBytes(result.Affected.ToString(CultureInfo.InvariantCulture)), result.Affected, false);
    }

    /// <summary>Reads the rows of a statement to its end, because a failure can come with any row. Nobody receives them.</summary>
    /// <param name="rows">Returned rows, or null.</param>
    /// <param name="cancellationToken">Stops reading.</param>
    /// <returns>Completion of the statement.</returns>
    private static async Task FinishAsync(ResultSet? rows, CancellationToken cancellationToken)
    {
        if (rows is not null)
        {
            _ = await rows.Rows.LongCountAsync(cancellationToken).ConfigureAwait(false);
        }
    }
}
