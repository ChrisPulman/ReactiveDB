// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Frozen;
using System.Text.RegularExpressions;

namespace ReactiveDB;

/// <summary>Parses statement boundaries and command forms without resolving catalog names.</summary>
internal static class SqlScriptParser
{
    /// <summary>Projection keyword.</summary>
    private const string SelectKeyword = "SELECT";

    /// <summary>Relational source keyword.</summary>
    private const string From = "FROM";

    /// <summary>Stands for every qualified table, column or type during parsing.</summary>
    private const string QualifiedName = "relation";

    /// <summary>Numeric expressions with no access to variables, names or callbacks.</summary>
    private static readonly Regex Arithmetic = new(
        @"\A[0-9][0-9. +*/%()-]*\z",
        RegexOptions.CultureInvariant | RegexOptions.NonBacktracking,
        TimeSpan.FromSeconds(1));

    /// <summary>Protect quoted text while reducing qualified destinations to the local write grammar.</summary>
    private static readonly Regex Names = new(
        """'(?:[^']|'')*'|"(?:""|[^"])*"|\bCOLLATE\s+\w+(?:\.\w+)*|(?<temporary>\bCREATE\s+(?:OR\s+REPLACE\s+)?TEMP(?:ORARY)?\s+)|(?<qualified>\b[\p{L}_]\w*\s*\.\s*\w+)""",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking,
        TimeSpan.FromSeconds(1));

    /// <summary>Session commands and prepared invocations.</summary>
    private static readonly FrozenSet<string> Session = Words("PREPARE DEALLOCATE EXECUTE SET RESET USE");

    /// <summary>Result-producing query forms.</summary>
    private static readonly FrozenSet<string> Queries = Words("SELECT VALUES FROM EXPLAIN SHOW DESCRIBE SUMMARIZE PIVOT UNPIVOT");

    /// <summary>Tokens requiring a following expression or clause.</summary>
    private static readonly FrozenSet<string> Incomplete = Words("SELECT FROM WHERE AS SET RETURNING BY JOIN AND OR INTO , + - / =");

    /// <summary>Provides names for syntax validation before a script has executed any DDL.
    /// Pending names use a permissive scalar during parsing only. Execution binds the full declaration.</summary>
    /// <param name="definitions">Catalog before execution.</param>
    /// <param name="statements">Statements to parse.</param>
    /// <returns>Temporary name scope.</returns>
    internal static SqlNamedType.Scope EnterTypes(SqlDefinitions definitions, List<string> statements)
    {
        foreach (var statement in statements)
        {
            if (SqlTypeStatement.Match(statement) is not { } match || match.Groups["drop"].Success)
            {
                continue;
            }

            definitions = AddPlaceholder(definitions, match.Groups["name"].Value.Split('.')[^1].Trim().Trim('"'));
        }

        return SqlNamedType.Enter(definitions.Types.IsEmpty ? definitions : AddPlaceholder(definitions, QualifiedName));
    }

    /// <summary>Checks every command before opening the atomic writer.</summary>
    /// <param name="statements">Unframed commands.</param>
    /// <param name="definitions">Script catalog.</param>
    /// <param name="token">Parse cancellation.</param>
    /// <param name="ordinal">Position used by batch diagnostics.</param>
    internal static void ValidateBatch(List<string> statements, SqlDefinitions definitions, CancellationToken token, ref int ordinal)
    {
        using var types = EnterTypes(definitions, statements);
        var first = ordinal;
        foreach (var statement in statements)
        {
            ordinal++;
            token.ThrowIfCancellationRequested();
            _ = Parse(statement);
        }

        ordinal = first;
    }

    /// <summary>Parses a normalized, nonempty statement before any script execution.</summary>
    /// <param name="sql">Single statement.</param>
    /// <returns>Result channel.</returns>
    /// <exception cref="FormatException">Invalid statement syntax.</exception>
    internal static SqlScriptKind Parse(string sql)
    {
        using var types = SqlStatementLimits.EnterParse(sql);
        var (control, _) = SqlScriptSyntax.GetTransactionControl(sql);
        if (control != SqlScriptSyntax.TransactionControl.None)
        {
            return control == SqlScriptSyntax.TransactionControl.Invalid
                ? throw new FormatException("Invalid transaction control.")
                : SqlScriptKind.Command;
        }

        if (SqlCheckpoint.TryParse(sql, out _))
        {
            return SqlScriptKind.Command;
        }

        sql = SqlQuotedNames.Lower(sql);
        var tokens = SqlTokens.Tokenize(sql);
        var returning = Validate(sql, tokens);
        var verb = SqlParameterCte.Verb(sql);
        if (Session.Contains(verb))
        {
            return SqlSession.ParseSession(sql, verb);
        }

        if (verb == "WITH")
        {
            return ParseWith(sql[verb.Length..]);
        }

        return Queries.Contains(verb) ? ParseQuery(sql, verb) : ParseWrite(sql, returning);
    }

    /// <summary>Adds a type that accepts every scalar.</summary>
    /// <param name="definitions">Catalog used for parsing.</param>
    /// <param name="name">Type name.</param>
    /// <returns>Extended catalog.</returns>
    private static SqlDefinitions AddPlaceholder(SqlDefinitions definitions, string name)
    {
        const string text = "VARCHAR";
        var placeholder = new SqlNamedType(name, Guid.Empty, text, [], []) { Underlying = text, Convert = SqlCast.Resolve(text) };
        return definitions with { Types = definitions.Types.SetItem(name, placeholder) };
    }

    /// <summary>Creates an ordinal keyword set.</summary>
    /// <param name="text">Space-separated tokens.</param>
    /// <returns>Keyword lookup.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static FrozenSet<string> Words(string text) => text.Split(' ').ToFrozenSet(StringComparer.Ordinal);

    /// <summary>Checks the result projection independently of relation resolution.</summary>
    /// <param name="sql">Query text.</param>
    /// <param name="verb">Query keyword.</param>
    /// <returns>Query channel.</returns>
    /// <exception cref="FormatException">Missing query body or VALUES row.</exception>
    private static SqlScriptKind ParseQuery(string sql, string verb)
    {
        var body = sql.AsSpan(verb.Length).TrimStart();
        if (body.IsEmpty || (verb == "VALUES" && body[0] != '('))
        {
            throw new FormatException("Expected a query body.");
        }

        if (verb == SelectKeyword)
        {
            var from = SqlGrammar.FindClause(sql, From);
            var statement = from < 0 ? SqlConstants.Standalone(body) : SqlConstants.Standalone(sql.AsSpan(verb.Length, from - verb.Length));
            var fields = SqlGrammar.Split(SqlGrammar.Projection(statement, out _));
            foreach (var field in fields)
            {
                ValidateField(field);
            }
        }

        return SqlScriptKind.Query;
    }

    /// <summary>Checks expressions which need no catalog or function resolution.</summary>
    /// <param name="field">Single projection with optional alias.</param>
    private static void ValidateField(string field)
    {
        var alias = SqlGrammar.ColumnAlias.Match(field);
        var expression = alias.Success ? alias.Groups["input"].Value : field;
        if (Arithmetic.IsMatch(expression))
        {
            _ = new SqlExpression<int>(expression, []).Bind();
        }
    }

    /// <summary>Parses definition bodies and the terminal command.</summary>
    /// <param name="text">Remainder after WITH.</param>
    /// <returns>Terminal channel.</returns>
    /// <exception cref="FormatException">Invalid definition.</exception>
    private static SqlScriptKind ParseWith(string text)
    {
        text = text[SqlNesting.Recursive.Match(text).Length..];
        while (true)
        {
            var header = SqlNesting.Header.Match(text);
            if (!header.Success)
            {
                throw new FormatException("Expected a WITH definition.");
            }

            var close = SqlNesting.Close(text, header.Length);
            _ = Parse(text[header.Length..close].Trim());
            text = text[(close + 1)..].TrimStart();
            if (!text.StartsWith(','))
            {
                return Parse(text);
            }

            text = text[1..];
        }
    }

    /// <summary>Parses local command grammar before catalog resolution.</summary>
    /// <param name="sql">Statement text.</param>
    /// <param name="returning">Whether a projection is present.</param>
    /// <returns>Mutation channel.</returns>
    private static SqlScriptKind ParseWrite(string sql, bool returning)
    {
        if (SqlTransfer.Owns(sql))
        {
            _ = SqlTransfer.Parse(sql);
            return SqlScriptKind.Command;
        }

        if (DatabaseTransaction.SchemaStatement.IsMatch(sql) || SqlMacro.Match(sql) is not null || SqlTypeStatement.Match(sql) is not null || SqlFtsCommand.Parse(sql) is not null)
        {
            return SqlScriptKind.Command;
        }

        var local = Names.Replace(sql, LocalName);
        if (SqlCreateTable.TryRead(local, out var creation))
        {
            if (creation.IsQuery)
            {
                _ = Parse(creation.Source);
            }
            else
            {
                _ = new SqlLayout(creation.Source, !SqlNamedType.Active);
            }

            return SqlScriptKind.Command;
        }

        return SqlMethodStatement.Parse(local) is null ? ParseMutation(local, returning) : SqlScriptKind.Command;
    }

    /// <summary>Checks view and mutation sources.</summary>
    /// <param name="local">Local SQL.</param>
    /// <param name="returning">Result marker.</param>
    /// <returns>Execution channel.</returns>
    private static SqlScriptKind ParseMutation(string local, bool returning)
    {
        var command = SqlCommand.Parse(local, returning);
        if (command.Groups["query"] is { Success: true } query)
        {
            _ = Parse(query.Value);
        }

        if (command.Groups["input"] is { Success: true } input && !command.Groups["defaultRow"].Success)
        {
            _ = Parse(input.Value);
        }

        return returning ? SqlScriptKind.Returning : SqlScriptKind.Command;
    }

    /// <summary>Preserves quoted text and removes namespace modifiers.</summary>
    /// <param name="match">Matched token.</param>
    /// <returns>Local spelling.</returns>
    private static string LocalName(Match match)
    {
        if (match.Groups["temporary"].Success)
        {
            return "CREATE ";
        }

        return match.Groups["qualified"].Success ? QualifiedName : match.Value;
    }

    /// <summary>Checks matching group delimiters.</summary>
    /// <param name="groups">Current nesting.</param>
    /// <param name="word">Token text.</param>
    /// <exception cref="FormatException">Unexpected closing delimiter.</exception>
    private static void Group(Stack<char> groups, string word)
    {
        if (word is "(" or "[" or "{")
        {
            groups.Push(word[0]);
        }
        else if (word is ")" or "]" or "}" && (!groups.TryPop(out var open) || "([{".IndexOf(open) != ")]}".IndexOf(word[0])))
        {
            throw new FormatException("Mismatched SQL delimiters.");
        }
    }

    /// <summary>Detects a missing expression between delimiters.</summary>
    /// <param name="previous">Previous token.</param>
    /// <param name="word">Current token.</param>
    /// <returns>Whether an expression is absent.</returns>
    private static bool Missing(string previous, string word) =>
        previous is SelectKeyword or "," or "+" or "=" && word is From or "," or ")";

    /// <summary>Validates nested groups, expression boundaries and the outer projection marker.</summary>
    /// <param name="sql">Normalized text.</param>
    /// <param name="tokens">Tokens followed by an empty sentinel.</param>
    /// <returns>Whether the statement requests RETURNING.</returns>
    /// <exception cref="FormatException">An incomplete statement or mismatched group.</exception>
    private static bool Validate(string sql, List<SqlToken> tokens)
    {
        var groups = new Stack<char>();
        var returning = false;
        var previous = string.Empty;
        for (var i = 0; i < tokens.Count - 1; i++)
        {
            var word = SqlTokens.Upper(sql, tokens[i]);
            Group(groups, word);
            if (groups.Count == 0 && word == "RETURNING")
            {
                returning = true;
            }

            if (Missing(previous, word))
            {
                throw new FormatException("Missing projection expression.");
            }

            previous = word;
        }

        if (groups.Count != 0 || Incomplete.Contains(previous))
        {
            throw new FormatException("Incomplete SQL statement.");
        }

        return returning;
    }
}
