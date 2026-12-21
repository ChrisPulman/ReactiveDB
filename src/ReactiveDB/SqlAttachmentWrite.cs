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
    /// <param name="selection">Optional active catalog and schema.</param>
    /// <returns>Target executor and its local SQL.</returns>
    /// <exception cref="InvalidOperationException">A write crosses catalogs or targets a read-only database.</exception>
    internal static (ISqlReturningExecutor Executor, string Statement) Bind(
        string sql,
        SqlAttachedDatabase primary,
        Dictionary<string, SqlAttachedDatabase> bindings,
        SqlCatalogSelection? selection = null) =>
        selection is null && (bindings.Count == 0 || !sql.Contains('.'))
            ? (primary.Executor, sql)
            : Route(SqlComments.Normalize(sql), primary, bindings, selection);

    /// <summary>Resolves the target and every referenced catalog before execution.</summary>
    /// <param name="sql">Normalized SQL.</param>
    /// <param name="primary">Primary catalog.</param>
    /// <param name="bindings">Attached handles.</param>
    /// <param name="selection">Selected namespace.</param>
    /// <returns>Executor and statement.</returns>
    /// <exception cref="InvalidOperationException">The target is read-only or references another catalog.</exception>
    /// <exception cref="FormatException">The statement is empty.</exception>
    private static (ISqlReturningExecutor Executor, string Statement) Route(
        string sql,
        SqlAttachedDatabase primary,
        Dictionary<string, SqlAttachedDatabase> bindings,
        SqlCatalogSelection? selection)
    {
        var tokens = SqlTokens.Tokenize(sql);
        var edits = new List<SqlEdit>();
        var target = selection?.Database ?? primary;
        var first = Target(sql, tokens);
        if (tokens.Count == 1)
        {
            throw new FormatException("Expected a SQL command.");
        }

        var schemaDefinition = SqlTokens.Upper(sql, tokens[1]) == "SCHEMA";
        for (var index = 1; index < tokens.Count - 1; index++)
        {
            if (!IsRelation(sql, tokens, index, first))
            {
                continue;
            }

            var routed = Relation(sql, tokens, index, primary, bindings, selection, schemaDefinition);
            if (index == first)
            {
                target = routed.Database;
            }

            if (target != routed.Database)
            {
                throw new InvalidOperationException("A mutation requires a single writable catalog.");
            }

            if (routed.Edit is { } edit)
            {
                edits.Add(edit);
            }
        }

        if (target.ReadOnly)
        {
            throw new InvalidOperationException("A mutation requires a single writable catalog.");
        }

        return (target.Executor, SqlTokens.Apply(sql, edits));
    }

    /// <summary>Resolves a relation catalog and emits its destination-local qualification.</summary>
    /// <param name="sql">Statement text.</param>
    /// <param name="tokens">Token stream.</param>
    /// <param name="index">First name token.</param>
    /// <param name="primary">Primary catalog.</param>
    /// <param name="bindings">Attached catalogs.</param>
    /// <param name="selection">Active namespace.</param>
    /// <param name="schemaDefinition">Whether schema names are being declared.</param>
    /// <returns>Resolved database and optional SQL edit.</returns>
    private static (SqlAttachedDatabase Database, SqlEdit? Edit) Relation(
        string sql,
        List<SqlToken> tokens,
        int index,
        SqlAttachedDatabase primary,
        Dictionary<string, SqlAttachedDatabase> bindings,
        SqlCatalogSelection? selection,
        bool schemaDefinition)
    {
        var database = selection?.Database ?? primary;
        var qualified = tokens[index + 1].Kind == SqlTokenKind.Dot;
        var name = SqlIdentifier.Decode(SqlTokens.Text(sql, tokens[index]));
        if (qualified && Catalog(name, primary, bindings) is { } attached)
        {
            return (attached, Prefix(tokens, index, schemaDefinition));
        }

        if (!qualified && selection is not null && !schemaDefinition)
        {
            var replacement = $"{SqlIdentifier.Quote(selection.Schema)}.{SqlIdentifier.Quote(name)}";
            return (database, new SqlEdit(tokens[index].Start, tokens[index].Length, replacement));
        }

        return (database, null);
    }

    /// <summary>Resolves a catalog prefix or leaves an ordinary schema intact.</summary>
    /// <param name="name">First identifier.</param>
    /// <param name="primary">Primary catalog.</param>
    /// <param name="bindings">Attached handles.</param>
    /// <returns>Catalog handle or null.</returns>
    private static SqlAttachedDatabase? Catalog(string name, SqlAttachedDatabase primary, Dictionary<string, SqlAttachedDatabase> bindings) =>
        name.Equals(SqlInformation.Catalog, StringComparison.OrdinalIgnoreCase) ? primary : bindings.GetValueOrDefault(name);

    /// <summary>Removes a catalog qualifier and preserves explicit schema references.</summary>
    /// <param name="tokens">Parsed tokens.</param>
    /// <param name="index">Catalog index.</param>
    /// <param name="schemaDefinition">Whether the object is a schema.</param>
    /// <returns>Catalog edit.</returns>
    /// <exception cref="FormatException">A qualifier lacks its object name.</exception>
    private static SqlEdit Prefix(List<SqlToken> tokens, int index, bool schemaDefinition)
    {
        const int secondDot = 3;
        var start = tokens[index].Start;
        var end = tokens[index + 1].Start + tokens[index + 1].Length;
        if (index + secondDot >= tokens.Count)
        {
            throw new FormatException("Expected a name after the catalog qualifier.");
        }

        var qualified = tokens[index + secondDot].Kind == SqlTokenKind.Dot;
        return new(start, end - start, schemaDefinition || qualified ? string.Empty : $"{SqlInformation.Schema}.");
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
