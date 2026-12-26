// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using System.Text.RegularExpressions;

namespace ReactiveDB;

/// <summary>Shared transaction controls and script boundaries.</summary>
internal static class SqlScriptSyntax
{
    /// <summary>Recognizes a single optionally quoted savepoint name.</summary>
    private static readonly Regex SavepointName = new(
        """\A(?:(?<keyword>SAVEPOINT)\s+)?(?<name>[\p{L}_][\p{L}\p{N}_]*|"(?:[^"]|"")+")\z""",
        RegexOptions.CultureInvariant | RegexOptions.IgnoreCase | RegexOptions.NonBacktracking,
        TimeSpan.FromSeconds(1));

    /// <summary>Classifies statements for batch framing.</summary>
    internal enum TransactionControl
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

    /// <summary>Finds the most recent live capture with the given name.</summary>
    /// <param name="points">Live savepoints in creation order.</param>
    /// <param name="name">Name used by the control statement.</param>
    /// <returns>Index of the savepoint.</returns>
    /// <exception cref="ArgumentException">The savepoint is not live.</exception>
    internal static int FindSavepoint(List<(string Name, DatabaseTransaction.Savepoint State, long Affected)> points, string name)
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

    /// <summary>Recognizes transaction controls by their leading unquoted keyword and remaining tokens.</summary>
    /// <param name="statement">A trimmed statement with comments removed.</param>
    /// <returns>The control kind, if any.</returns>
    internal static (TransactionControl Kind, string Name) GetTransactionControl(ReadOnlySpan<char> statement)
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

    /// <summary>Splits scripts outside quoted text.</summary>
    /// <param name="sql">The script with comments normalized.</param>
    /// <returns>The parsed statements.</returns>
    internal static List<string> Split(string sql)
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
