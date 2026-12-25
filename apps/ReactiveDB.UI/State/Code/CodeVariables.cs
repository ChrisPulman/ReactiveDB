// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Native;

namespace ReactiveDB.UI.State.Code;

/// <summary>Tells the parameters of a statement from variables and named arguments, which are written alike on some servers.</summary>
/// <param name="syntax">Language.</param>
/// <param name="sql">Script.</param>
/// <param name="statement">Place of the statement.</param>
/// <param name="variables">Receives the variables that the statement assigns.</param>
internal sealed class CodeVariables(CodeSyntax syntax, string sql, CodeStatement statement, ISet<string> variables)
{
    /// <summary>Words that end a list of variables or arguments.</summary>
    private static readonly HashSet<string>.AlternateLookup<ReadOnlySpan<char>> Verbs =
        NativeWords.Lookup("SELECT", "INSERT", "UPDATE", "DELETE", "MERGE", "WITH", "IF", "WHILE", "BEGIN", "END", "PRINT", "RETURN", "DECLARE", "SET", "EXEC", "EXECUTE", "FROM", "WHERE");

    /// <summary>Objects whose definition has parameters of its own.</summary>
    private static readonly HashSet<string>.AlternateLookup<ReadOnlySpan<char>> Routines = NativeWords.Lookup("TRIGGER", "FUNCTION", "PROCEDURE", "PROC", "EVENT");

    /// <summary>Statement as text.</summary>
    private readonly string _text = sql[statement.Start..statement.End];

    /// <summary>Verb before the present token.</summary>
    private string _verb = string.Empty;

    /// <summary>Adds the parameters of the statement.</summary>
    /// <param name="found">Receives the tokens with their place in the script.</param>
    internal void Read(List<CodeToken> found)
    {
        var tokens = CodeStatements.Tokens(syntax, _text);
        if (IsStored(tokens))
        {
            return;
        }

        for (var index = 0; index < tokens.Count; index++)
        {
            var token = tokens[index];
            if (token.Kind is CodeTokenKind.Keyword && Verbs.Contains(token.In(_text)))
            {
                _verb = token.In(_text).ToString().ToUpperInvariant();
            }
            else if (token.Kind is CodeTokenKind.Parameter)
            {
                Add(tokens, index, found);
            }
        }
    }

    /// <summary>Reports whether the statement stores a routine or a prepared statement, whose parameters receive their values when it is called.</summary>
    /// <param name="tokens">Tokens.</param>
    /// <returns>Whether parameters are not asked for.</returns>
    private bool IsStored(List<CodeToken> tokens)
    {
        if (tokens.Count > 0 && tokens[0].Is(_text, "PREPARE"))
        {
            return true;
        }

        if (tokens.Count == 0 || (!tokens[0].Is(_text, "CREATE") && !tokens[0].Is(_text, "ALTER")))
        {
            return false;
        }

        foreach (var token in tokens)
        {
            var word = token.In(_text);
            if (Routines.Contains(word) || word is "(" || token.Is(_text, "AS"))
            {
                return Routines.Contains(word);
            }
        }

        return false;
    }

    /// <summary>Adds a parameter, or remembers a variable.</summary>
    /// <param name="tokens">Tokens.</param>
    /// <param name="index">Token with the mark.</param>
    /// <param name="found">Receives the parameter.</param>
    private void Add(List<CodeToken> tokens, int index, List<CodeToken> found)
    {
        var token = tokens[index];
        var isVariable = token.In(_text)[0] is '@' && syntax.Language is CodeLanguage.SqlServer or CodeLanguage.MySql;
        if (isVariable && IsArgument(tokens, index))
        {
            return;
        }

        if (isVariable && IsAssigned(tokens, index))
        {
            _ = variables.Add(token.In(_text).ToString());
            return;
        }

        found.Add(token with { Start = token.Start + statement.Start });
    }

    /// <summary>Reports whether a name belongs to an argument of a procedure.</summary>
    /// <param name="tokens">Tokens.</param>
    /// <param name="index">Token with the mark.</param>
    /// <returns>Whether a value follows it.</returns>
    private bool IsArgument(List<CodeToken> tokens, int index) => _verb is "EXEC" or "EXECUTE" && Follows(tokens, index, "=");

    /// <summary>Reports whether a statement gives a value to a variable.</summary>
    /// <param name="tokens">Tokens.</param>
    /// <param name="index">Token with the mark.</param>
    /// <returns>Whether it is declared, set or filled there.</returns>
    private bool IsAssigned(List<CodeToken> tokens, int index) => syntax.Language is CodeLanguage.SqlServer
        ? _verb is "DECLARE" && index > 0 && (tokens[index - 1].Is(_text, "DECLARE") || tokens[index - 1].Is(_text, ","))
        : (_verb is "SET" && Follows(tokens, index, "=")) || Follows(tokens, index, ":=") || (index > 0 && tokens[index - 1].Is(_text, "INTO"));

    /// <summary>Reports whether a symbol follows a token.</summary>
    /// <param name="tokens">Tokens.</param>
    /// <param name="index">Token.</param>
    /// <param name="symbol">Expected symbol.</param>
    /// <returns>Whether it is next.</returns>
    private bool Follows(List<CodeToken> tokens, int index, string symbol) => index + 1 < tokens.Count && tokens[index + 1].Is(_text, symbol);
}
