// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Executes a parsed script in statement order.</summary>
public sealed partial class DatabaseConnection
{
    /// <summary>Parses a script before execution and materializes each result before advancing.</summary>
    /// <param name="sql">SQL statements separated by semicolons.</param>
    /// <param name="cancellationToken">Cancellation before or during a statement.</param>
    /// <returns>Ordered query and RETURNING results, excluding commands without rows.</returns>
    /// <remarks>Writes autocommit individually outside BEGIN. Execution stops at the first error.
    /// An open transaction survives the end of the script. Use ExecuteBatchAsync on the database for atomic batches.</remarks>
    public async ValueTask<IReadOnlyList<SqlScriptResult>> ExecuteScriptAsync(string sql, CancellationToken cancellationToken)
    {
        var statements = SqlScriptSyntax.Split(SqlComments.Normalize(SqlComments.Prepare(sql, cancellationToken)));
        cancellationToken.ThrowIfCancellationRequested();
        await EnterAsync(cancellationToken).ConfigureAwait(false);
        var ordinal = 0;
        try
        {
            _ = State;
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _closing.Token);
            var token = linked.Token;
            using var types = SqlScriptParser.EnterTypes(_primary.Current.Definitions, statements);
            var plan = new SqlScriptKind[statements.Count];
            for (var i = 0; i < statements.Count; i++)
            {
                ordinal = i + 1;
                token.ThrowIfCancellationRequested();
                plan[i] = SqlScriptParser.Parse(statements[i]);
            }

            var results = new List<SqlScriptResult>();
            for (var i = 0; i < statements.Count; i++)
            {
                ordinal = i + 1;
                token.ThrowIfCancellationRequested();
                var statement = statements[i];
                var kind = plan[i] == SqlScriptKind.Execute ? (State.Selection?.Database ?? _primary).Current.Session.PreparedKind(statement) : plan[i];
                if (kind == SqlScriptKind.Query)
                {
                    var rows = _transaction is { } active ? active.Query(statement, token) : QuerySql(statement, token);
                    results.Add(new(ordinal, await rows.ToArrayAsync(token).ConfigureAwait(false)));
                }
                else if (kind == SqlScriptKind.Returning)
                {
                    results.Add(new(ordinal, await ReturningLockedAsync(statement, token).ConfigureAwait(false)));
                }
                else
                {
                    _ = await ExecuteLockedAsync(statement, token).ConfigureAwait(false);
                }
            }

            return results;
        }
        catch (Exception error)
        {
            SqlDiagnostic.Rebase(error, sql, Math.Max(1, ordinal));
            throw;
        }
        finally
        {
            _ = _gate.Writer.TryWrite(0);
        }
    }
}
