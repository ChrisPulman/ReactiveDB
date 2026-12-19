// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;

namespace ReactiveDB;

/// <summary>Atomic SQL script execution.</summary>
public static class SqlBatchExtensions
{
    /// <summary>Classifies statements for batch framing.</summary>
    private enum TransactionControl
    {
        /// <summary>An ordinary statement.</summary>
        None = 0,

        /// <summary>A frame opener.</summary>
        Begin = 1,

        /// <summary>A frame closer that publishes the batch.</summary>
        Commit = 2,

        /// <summary>A frame closer that discards the batch.</summary>
        Rollback = 3,

        /// <summary>A malformed transaction control.</summary>
        Invalid = 4,

        /// <summary>A frame opener that requires the TRANSACTION keyword.</summary>
        Start = 5,
    }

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
                cancellation.ThrowIfCancellationRequested();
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
    /// <exception cref="ArgumentException">Framing is malformed or incomplete.</exception>
    private static bool Unframe(List<string> statements)
    {
        var framed = false;
        for (var i = 0; i < statements.Count; i++)
        {
            var control = GetTransactionControl(statements[i]);
            if (control == TransactionControl.None)
            {
                continue;
            }

            if (control == TransactionControl.Begin && i == 0)
            {
                framed = true;
                continue;
            }

            if (framed && i == statements.Count - 1 && control is TransactionControl.Commit or TransactionControl.Rollback)
            {
                statements.RemoveAt(i);
                statements.RemoveAt(0);
                return control == TransactionControl.Rollback;
            }

            throw new ArgumentException("Invalid transaction control: an opener must be first and COMMIT, ROLLBACK or ABORT must close the frame.", nameof(statements));
        }

        if (framed)
        {
            throw new ArgumentException("A framed script requires COMMIT, ROLLBACK or ABORT.", nameof(statements));
        }

        return false;
    }

    /// <summary>Recognizes transaction controls by their leading unquoted keyword and remaining tokens.</summary>
    /// <param name="statement">A trimmed statement with comments removed.</param>
    /// <returns>The control kind, if any.</returns>
    private static TransactionControl GetTransactionControl(ReadOnlySpan<char> statement)
    {
        var end = LeadingWordLength(statement);
        var control = GetControlKeyword(statement[..end]);
        var suffix = statement[end..].TrimStart();
        return control switch
        {
            TransactionControl.Begin when suffix.IsEmpty => TransactionControl.Begin,
            TransactionControl.Begin or TransactionControl.Start => suffix.Equals("TRANSACTION", StringComparison.OrdinalIgnoreCase) ? TransactionControl.Begin : TransactionControl.Invalid,
            TransactionControl.Commit or TransactionControl.Rollback when !suffix.IsEmpty => TransactionControl.Invalid,
            _ => control,
        };
    }

    /// <summary>Classifies the leading word of a statement.</summary>
    /// <param name="keyword">The leading word.</param>
    /// <returns>The control kind, if any.</returns>
    private static TransactionControl GetControlKeyword(ReadOnlySpan<char> keyword)
    {
        if (keyword.Equals("BEGIN", StringComparison.OrdinalIgnoreCase))
        {
            return TransactionControl.Begin;
        }

        if (keyword.Equals("START", StringComparison.OrdinalIgnoreCase))
        {
            return TransactionControl.Start;
        }

        if (keyword.Equals("COMMIT", StringComparison.OrdinalIgnoreCase))
        {
            return TransactionControl.Commit;
        }

        return keyword.Equals("ROLLBACK", StringComparison.OrdinalIgnoreCase) || keyword.Equals("ABORT", StringComparison.OrdinalIgnoreCase)
            ? TransactionControl.Rollback
            : TransactionControl.None;
    }

    /// <summary>Finds the end of the leading unquoted SQL word.</summary>
    /// <param name="statement">The statement.</param>
    /// <returns>The number of leading word characters.</returns>
    private static int LeadingWordLength(ReadOnlySpan<char> statement)
    {
        var end = 0;
        while (end < statement.Length && (char.IsLetterOrDigit(statement[end]) || statement[end] == '_'))
        {
            end++;
        }

        return end;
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
