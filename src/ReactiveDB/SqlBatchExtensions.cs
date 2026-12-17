// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;

namespace ReactiveDB;

/// <summary>Atomic SQL script execution.</summary>
public static class SqlBatchExtensions
{
    /// <summary>Extensions for an in-memory database.</summary>
    /// <param name="database">The target database.</param>
    extension(Database database)
    {
        /// <summary>Executes a script atomically.</summary>
        /// <param name="sql">The SQL script.</param>
        /// <param name="cancellationToken">Cancels staging or publication.</param>
        /// <returns>The affected row count.</returns>
        public ValueTask<long> ExecuteBatchAsync(string sql, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(database);
            return ExecuteAsync(database.WriteAsync, sql, cancellationToken);
        }
    }

    /// <summary>Extensions for a persistent database.</summary>
    /// <param name="database">The target database.</param>
    extension(DatabaseFile database)
    {
        /// <summary>Executes a script atomically.</summary>
        /// <param name="sql">The SQL script.</param>
        /// <param name="cancellationToken">Cancels staging or publication.</param>
        /// <returns>The affected row count.</returns>
        public ValueTask<long> ExecuteBatchAsync(string sql, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(database);
            return ExecuteAsync(database.WriteAsync, sql, cancellationToken);
        }
    }

    /// <summary>Stages the script and publishes only successful commits.</summary>
    /// <param name="write">The atomic writer.</param>
    /// <param name="sql">The script.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>The affected count.</returns>
    private static async ValueTask<long> ExecuteAsync(Func<Func<DatabaseTransaction, CancellationToken, ValueTask>, CancellationToken, ValueTask<long>> write, string sql, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(sql);
        token.ThrowIfCancellationRequested();
        var statements = Split(sql);
        var rollback = Unframe(statements);
        var aborted = new OperationCanceledException("Explicit script rollback.");
        long affected = 0;
        async ValueTask StageAsync(DatabaseTransaction transaction, CancellationToken cancellation)
        {
            foreach (var statement in statements)
            {
                affected += await transaction.ExecuteSqlAsync(statement, cancellation).ConfigureAwait(false);
            }

            if (rollback)
            {
                throw aborted;
            }
        }

        try
        {
            _ = await write(StageAsync, token).ConfigureAwait(false);
        }
        catch (OperationCanceledException exception) when (ReferenceEquals(exception, aborted))
        {
            return 0;
        }

        return affected;
    }

    /// <summary>Validates and removes optional transaction framing.</summary>
    /// <param name="statements">Script statements.</param>
    /// <returns>Whether rollback was requested.</returns>
    /// <exception cref="ArgumentException">Framing is incomplete.</exception>
    private static bool Unframe(List<string> statements)
    {
        if (statements.Count == 0 || !(statements[0].Equals("BEGIN", StringComparison.OrdinalIgnoreCase) || statements[0].Equals("BEGIN TRANSACTION", StringComparison.OrdinalIgnoreCase)))
        {
            return false;
        }

        statements.RemoveAt(0);
        if (statements.Count == 0 || !(statements[^1].Equals("COMMIT", StringComparison.OrdinalIgnoreCase) || statements[^1].Equals("ROLLBACK", StringComparison.OrdinalIgnoreCase)))
        {
            throw new ArgumentException("A framed script requires COMMIT or ROLLBACK.", nameof(statements));
        }

        var rollback = statements[^1].Equals("ROLLBACK", StringComparison.OrdinalIgnoreCase);
        statements.RemoveAt(statements.Count - 1);
        return rollback;
    }

    /// <summary>Splits scripts outside comments and quoted text.</summary>
    /// <param name="sql">The script.</param>
    /// <returns>The parsed statements.</returns>
    private static List<string> Split(string sql)
    {
        var result = new List<string>();
        var text = new StringBuilder();
        for (var i = 0; i < sql.Length; i++)
        {
            var c = sql[i];
            if (c is '\'' or '"')
            {
                AppendQuoted(sql, text, ref i);
            }
            else if (Starts(sql, i, "--"))
            {
                while (i < sql.Length && sql[i] != '\n')
                {
                    i++;
                }

                _ = text.Append(' ');
            }
            else if (Starts(sql, i, "/*"))
            {
                i = CommentEnd(sql, i);
                _ = text.Append(' ');
            }
            else if (c == ';')
            {
                AddStatement(result, text);
            }
            else
            {
                _ = text.Append(c);
            }
        }

        AddStatement(result, text);
        return result;
    }

    /// <summary>Tests a two-character comment delimiter.</summary>
    /// <param name="sql">The script.</param>
    /// <param name="index">The current index.</param>
    /// <param name="delimiter">The delimiter.</param>
    /// <returns>Whether the delimiter starts here.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static bool Starts(string sql, int index, string delimiter) => sql.AsSpan(index).StartsWith(delimiter, StringComparison.Ordinal);

    /// <summary>Finds the closing block comment delimiter.</summary>
    /// <param name="sql">The script.</param>
    /// <param name="index">The comment start.</param>
    /// <returns>The closing delimiter index.</returns>
    /// <exception cref="ArgumentException">The comment is unterminated.</exception>
    private static int CommentEnd(string sql, int index)
    {
        const int delimiterLength = 2;
        var end = sql.IndexOf("*/", index + delimiterLength, StringComparison.Ordinal);
        return end < 0 ? throw new ArgumentException("Unterminated comment.", nameof(sql)) : end + 1;
    }

    /// <summary>Copies a quoted literal or identifier including doubled quote escapes.</summary>
    /// <param name="sql">The script.</param>
    /// <param name="text">The statement buffer.</param>
    /// <param name="index">The quote start and closing index.</param>
    /// <exception cref="ArgumentException">The quote is unterminated.</exception>
    private static void AppendQuoted(string sql, StringBuilder text, ref int index)
    {
        var quote = sql[index];
        _ = text.Append(quote);
        index++;
        for (; index < sql.Length; index++)
        {
            var c = sql[index];
            _ = text.Append(c);
            if (c != quote)
            {
                continue;
            }

            if (index + 1 >= sql.Length || sql[index + 1] != quote)
            {
                return;
            }

            index++;
            _ = text.Append(quote);
        }

        throw new ArgumentException("Unterminated quoted literal.", nameof(sql));
    }

    /// <summary>Adds a nonempty statement and resets its buffer.</summary>
    /// <param name="result">The statements.</param>
    /// <param name="text">The statement buffer.</param>
    private static void AddStatement(List<string> result, StringBuilder text)
    {
        var statement = text.ToString().Trim();
        if (statement.Length > 0)
        {
            result.Add(statement);
        }

        _ = text.Clear();
    }
}
