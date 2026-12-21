// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Frozen;

namespace ReactiveDB;

/// <summary>Routes a single mutation without rewriting literals or column qualifiers.</summary>
internal static class SqlAttachmentWrite
{
    /// <summary>Target modifiers.</summary>
    private static readonly FrozenSet<string> Modifiers = FrozenSet.ToFrozenSet(["IF", "EXISTS", "NOT", "OR", "REPLACE", "IGNORE", "TEMP", "TEMPORARY"], StringComparer.Ordinal);

    /// <summary>Schema definition commands.</summary>
    private static readonly FrozenSet<string> Definitions = FrozenSet.ToFrozenSet(["CREATE", "ALTER", "DROP", "TRUNCATE"], StringComparer.Ordinal);

    /// <summary>Object kinds.</summary>
    private static readonly FrozenSet<string> Objects = FrozenSet.ToFrozenSet(["TABLE", "VIEW", "SCHEMA", "SEQUENCE"], StringComparer.Ordinal);

    /// <summary>Dependency markers.</summary>
    private static readonly FrozenSet<string> Sources = FrozenSet.ToFrozenSet(["FROM", "JOIN", "REFERENCES", "USING", "INTO"], StringComparer.Ordinal);

    /// <summary>Resolves one target and checks its relation dependencies before execution.</summary>
    /// <param name="sql">Original statement.</param>
    /// <param name="primary">Default target.</param>
    /// <param name="bindings">Attached catalogs.</param>
    /// <returns>Target executor and its local SQL.</returns>
    /// <exception cref="InvalidOperationException">A write crosses catalogs or targets a read-only database.</exception>
    internal static (ISqlReturningExecutor Executor, string Statement) Bind(
        string sql,
        SqlAttachedDatabase primary,
        Dictionary<string, SqlAttachedDatabase> bindings)
    {
        if (bindings.Count == 0 || !sql.Contains('.'))
        {
            return (primary.Executor, sql);
        }

        sql = SqlComments.Normalize(sql);
        var tokens = SqlTokens.Tokenize(sql);
        var edits = new List<SqlEdit>();
        var target = primary;
        var first = Target(sql, tokens);
        for (var index = 1; index < tokens.Count - 1; index++)
        {
            if (!IsRelation(sql, tokens, index, first))
            {
                continue;
            }

            var catalog = primary;
            if (tokens[index + 1].Kind == SqlTokenKind.Dot && bindings.TryGetValue(SqlIdentifier.Decode(SqlTokens.Text(sql, tokens[index])), out var attached))
            {
                catalog = attached;
                var start = tokens[index].Start;
                edits.Add(new(start, tokens[index + 1].Start + tokens[index + 1].Length - start, string.Empty));
            }

            if (index == first)
            {
                target = catalog;
            }

            if (target != catalog || target.ReadOnly)
            {
                throw new InvalidOperationException("A mutation requires a single writable catalog.");
            }
        }

        return (target.Executor, SqlTokens.Apply(sql, edits));
    }

    /// <summary>Recognizes a target or dependency identifier.</summary>
    /// <param name="sql">Statement text.</param>
    /// <param name="tokens">Token stream.</param>
    /// <param name="index">Candidate position.</param>
    /// <param name="first">Target position.</param>
    /// <returns>Whether to check this relation.</returns>
    private static bool IsRelation(string sql, List<SqlToken> tokens, int index, int first) =>
        tokens[index].Kind is SqlTokenKind.Word or SqlTokenKind.Quoted
        && (index == first || Sources.Contains(SqlTokens.Upper(sql, tokens[index - 1])));

    /// <summary>Locates a mutation target before considering any source clauses.</summary>
    /// <param name="sql">Normalized SQL.</param>
    /// <param name="tokens">Tokens including the end marker.</param>
    /// <returns>Target index or minus one.</returns>
    private static int Target(string sql, List<SqlToken> tokens)
    {
        var head = SqlTokens.Upper(sql, tokens[0]);
        if (head == "UPDATE")
        {
            return 1;
        }

        for (var index = 1; index < tokens.Count - 1; index++)
        {
            var word = SqlTokens.Upper(sql, tokens[index]);
            if (Modifiers.Contains(word))
            {
                continue;
            }

            if (Objects.Contains(word) && Definitions.Contains(head))
            {
                head = string.Empty;
                continue;
            }

            return Position(head, word, index);
        }

        return -1;
    }

    /// <summary>Maps the command prefix to a target.</summary>
    /// <param name="head">Statement kind.</param>
    /// <param name="word">First significant word.</param>
    /// <param name="index">Word position.</param>
    /// <returns>Target or minus one.</returns>
    private static int Position(string head, string word, int index) =>
        (head, word) switch
        {
            ("INSERT" or "MERGE", "INTO") or ("DELETE", "FROM") => index + 1,
            ("" or "TRUNCATE", _) => index,
            _ => -1,
        };
}
