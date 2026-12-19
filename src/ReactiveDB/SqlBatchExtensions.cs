// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using System.Text.RegularExpressions;

namespace ReactiveDB;

/// <summary>Atomic SQL script execution.</summary>
public static class SqlBatchExtensions
{
    /// <summary>Recognizes a single optionally quoted savepoint name.</summary>
    private static readonly Regex SavepointName = new(
        """\A(?:(?<keyword>SAVEPOINT)\s+)?(?<name>[\p{L}_][\p{L}\p{N}_]*|"(?:[^"]|"")+")\z""",
        RegexOptions.CultureInvariant | RegexOptions.IgnoreCase | RegexOptions.NonBacktracking,
        TimeSpan.FromSeconds(1));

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

        /// <summary>A named capture inside a transaction.</summary>
        Save = 6,

        /// <summary>A rollback to a named capture.</summary>
        Restore = 7,

        /// <summary>A release of a named capture.</summary>
        Release = 8,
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
        var statements = Split(SqlComments.Normalize(sql));
        var rollback = Unframe(statements);
        var aborted = new OperationCanceledException("Explicit script rollback.");
        long affected = 0;
        async ValueTask StageAsync(DatabaseTransaction transaction, CancellationToken cancellation)
        {
            var savepoints = new List<(string Name, DatabaseTransaction.Savepoint State, long Affected)>();
            foreach (var statement in statements)
            {
                cancellation.ThrowIfCancellationRequested();
                var (control, name) = GetTransactionControl(statement);
                switch (control)
                {
                    case TransactionControl.Save:
                    {
                        savepoints.Add((name, transaction.CaptureSavepoint(), affected));
                        break;
                    }

                    case TransactionControl.Restore or TransactionControl.Release:
                    {
                        var index = FindSavepoint(savepoints, name);
                        if (control == TransactionControl.Restore)
                        {
                            transaction.RestoreSavepoint(savepoints[index].State);
                            affected = savepoints[index].Affected;
                            index++;
                        }

                        savepoints.RemoveRange(index, savepoints.Count - index);
                        break;
                    }

                    default:
                    {
                        affected += await transaction.ExecuteSqlAsync(statement, cancellation).ConfigureAwait(false);
                        break;
                    }
                }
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

    /// <summary>Finds the most recent live capture with the given name.</summary>
    /// <param name="points">Live savepoints in creation order.</param>
    /// <param name="name">Name used by the control statement.</param>
    /// <returns>Index of the savepoint.</returns>
    /// <exception cref="ArgumentException">The savepoint is not live.</exception>
    private static int FindSavepoint(List<(string Name, DatabaseTransaction.Savepoint State, long Affected)> points, string name)
    {
        for (var index = points.Count - 1; index >= 0; index--)
        {
            if (string.Equals(points[index].Name, name, StringComparison.OrdinalIgnoreCase))
            {
                return index;
            }
        }

        throw new ArgumentException($"Unknown savepoint '{name}'.", nameof(name));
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
            var (control, _) = GetTransactionControl(statements[i]);
            if (IsInterior(control, framed))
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

    /// <summary>Checks which statements may appear within a frame.</summary>
    /// <param name="control">Statement kind.</param>
    /// <param name="framed">Whether the explicit transaction has begun.</param>
    /// <returns>Whether execution can continue within the batch.</returns>
    private static bool IsInterior(TransactionControl control, bool framed) =>
        control == TransactionControl.None || (framed && control is TransactionControl.Save or TransactionControl.Restore or TransactionControl.Release);

    /// <summary>Recognizes transaction controls by their leading unquoted keyword and remaining tokens.</summary>
    /// <param name="statement">A trimmed statement with comments removed.</param>
    /// <returns>The control kind, if any.</returns>
    private static (TransactionControl Kind, string Name) GetTransactionControl(ReadOnlySpan<char> statement)
    {
        var end = LeadingWordLength(statement);
        var control = GetControlKeyword(statement[..end]);
        var suffix = statement[end..].TrimStart();
        if (control is TransactionControl.Save or TransactionControl.Release)
        {
            return ParseSavepoint(control, suffix);
        }

        if (control == TransactionControl.Rollback && statement[..end].Equals("ROLLBACK", StringComparison.OrdinalIgnoreCase))
        {
            var word = LeadingWordLength(suffix);
            if (suffix[..word].Equals("TO", StringComparison.OrdinalIgnoreCase))
            {
                return ParseSavepoint(TransactionControl.Restore, suffix[word..].TrimStart());
            }
        }

        return (control switch
        {
            TransactionControl.Begin when suffix.IsEmpty => TransactionControl.Begin,
            TransactionControl.Begin or TransactionControl.Start => suffix.Equals("TRANSACTION", StringComparison.OrdinalIgnoreCase) ? TransactionControl.Begin : TransactionControl.Invalid,
            TransactionControl.Commit or TransactionControl.Rollback when !suffix.IsEmpty => TransactionControl.Invalid,
            _ => control,
        }, string.Empty);
    }

    /// <summary>Parses a savepoint name and rejects extra control tokens.</summary>
    /// <param name="control">The savepoint operation.</param>
    /// <param name="suffix">The statement after its operation keywords.</param>
    /// <returns>Parsed operation and name.</returns>
    private static (TransactionControl Kind, string Name) ParseSavepoint(TransactionControl control, ReadOnlySpan<char> suffix)
    {
        var match = SavepointName.Match(suffix.ToString());
        return match.Success && (control != TransactionControl.Save || !match.Groups["keyword"].Success)
            ? (control, SqlIdentifier.Decode(match.Groups["name"].Value))
            : (TransactionControl.Invalid, string.Empty);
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

        if (keyword.Equals("SAVEPOINT", StringComparison.OrdinalIgnoreCase))
        {
            return TransactionControl.Save;
        }

        if (keyword.Equals("RELEASE", StringComparison.OrdinalIgnoreCase))
        {
            return TransactionControl.Release;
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

    /// <summary>Splits scripts outside quoted text.</summary>
    /// <param name="sql">The script with comments normalized.</param>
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
