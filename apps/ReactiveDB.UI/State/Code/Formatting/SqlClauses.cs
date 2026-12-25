// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Native;

namespace ReactiveDB.UI.State.Code.Formatting;

/// <summary>Finds the clauses of a statement and their parts.</summary>
internal sealed class SqlClauses
{
    /// <summary>Most words of a join, such as NATURAL LEFT OUTER JOIN.</summary>
    private const int JoinWords = 4;

    /// <summary>Words that start a clause without looking at their neighbors.</summary>
    private static readonly HashSet<string>.AlternateLookup<ReadOnlySpan<char>> Starts =
        NativeWords.Lookup("SELECT", "WHERE", "HAVING", "LIMIT", "RETURNING", "WINDOW", "QUALIFY", "UNION", "INTERSECT", "VALUES", "FETCH");

    /// <summary>Words that can come before JOIN.</summary>
    private static readonly HashSet<string>.AlternateLookup<ReadOnlySpan<char>> Joins =
        NativeWords.Lookup("LEFT", "RIGHT", "FULL", "INNER", "OUTER", "CROSS", "NATURAL", "ASOF", "SEMI", "ANTI", "POSITIONAL", "LATERAL", "STRAIGHT_JOIN");

    /// <summary>Words that start a query in parentheses.</summary>
    private static readonly HashSet<string>.AlternateLookup<ReadOnlySpan<char>> Queries = NativeWords.Lookup("SELECT", "WITH", "VALUES", "FROM");

    /// <summary>Clauses whose parts are conditions.</summary>
    private static readonly HashSet<string>.AlternateLookup<ReadOnlySpan<char>> Conditions = NativeWords.Lookup("WHERE", "HAVING", "QUALIFY", "ON");

    /// <summary>Second words that belong to the head of a clause.</summary>
    private static readonly HashSet<string>.AlternateLookup<ReadOnlySpan<char>> Seconds = NativeWords.Lookup("BY", "ALL", "DISTINCT", "RECURSIVE");

    /// <summary>Statement in which the tokens are.</summary>
    private readonly string _sql;

    /// <summary>Tokens of the statement.</summary>
    private readonly List<CodeToken> _tokens;

    /// <summary>Token that closes the parentheses or CASE at each token, or -1.</summary>
    private readonly int[] _closing;

    /// <summary>Initializes a new instance of the <see cref="SqlClauses"/> class.</summary>
    /// <param name="sql">Statement.</param>
    /// <param name="tokens">Its tokens with comments.</param>
    internal SqlClauses(string sql, List<CodeToken> tokens)
    {
        _sql = sql;
        _tokens = tokens;
        _closing = new int[tokens.Count];
        Array.Fill(_closing, -1);
        var open = new Stack<int>();
        for (var index = 0; index < tokens.Count; index++)
        {
            if (Is(index, "(") || Is(index, "CASE"))
            {
                open.Push(index);
            }
            else if ((Is(index, ")") || Is(index, "END")) && open.TryPeek(out var start) && Is(start, "(") == Is(index, ")"))
            {
                _closing[open.Pop()] = index;
            }
        }
    }

    /// <summary>Reports whether a token is a word or symbol.</summary>
    /// <param name="index">Token.</param>
    /// <param name="word">Word.</param>
    /// <returns>Whether both are equal.</returns>
    internal bool Is(int index, string word) => index >= 0 && index < _tokens.Count && _tokens[index].Is(_sql, word);

    /// <summary>Finds the end of parentheses or CASE.</summary>
    /// <param name="index">Token.</param>
    /// <returns>Closing token, or -1 when the token opens nothing.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal int Close(int index) => _closing[index];

    /// <summary>Reports whether parentheses contain a query.</summary>
    /// <param name="index">Opening parenthesis.</param>
    /// <returns>Whether a query follows.</returns>
    internal bool IsQuery(int index)
    {
        if (!Is(index, "("))
        {
            return false;
        }

        index++;
        while (index < _tokens.Count && _tokens[index].Kind is CodeTokenKind.Comment)
        {
            index++;
        }

        return index < _tokens.Count && (Queries.Contains(_tokens[index].In(_sql)) || IsQuery(index));
    }

    /// <summary>Reports whether a token is the first one of its line.</summary>
    /// <param name="index">Token after the first one.</param>
    /// <returns>Whether a line break comes before it.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal bool StartsLine(int index) => _sql.AsSpan(_tokens[index - 1].End, _tokens[index].Start - _tokens[index - 1].End).Contains(CodeText.Break);

    /// <summary>Finds the next clause.</summary>
    /// <param name="start">First token of the present clause.</param>
    /// <param name="end">Token after the query.</param>
    /// <returns>First token of the next clause, or the end.</returns>
    internal int Next(int start, int end)
    {
        var index = Skip(start) + 1;
        while (index < end)
        {
            if (StartsClause(start, index))
            {
                break;
            }

            index = Skip(index) + 1;
        }

        // Comments on their own lines before a clause explain that clause.
        while (index < end && index - 1 > start && _tokens[index - 1].Kind is CodeTokenKind.Comment && StartsLine(index - 1))
        {
            index--;
        }

        return Math.Min(index, end);
    }

    /// <summary>Finds the content of a clause.</summary>
    /// <param name="start">First token of the clause.</param>
    /// <param name="end">Token after the clause.</param>
    /// <returns>First token after the words that name the clause.</returns>
    internal int Body(int start, int end)
    {
        var index = start;
        while (index < end && _tokens[index].Kind is CodeTokenKind.Comment)
        {
            index++;
        }

        var join = Join(index);
        if (join > 0)
        {
            return Math.Min(join + 1, end);
        }

        index++;
        return Math.Min(index < end && Seconds.Contains(_tokens[index].In(_sql)) ? index + 1 : index, end);
    }

    /// <summary>Divides the content of a clause.</summary>
    /// <param name="start">First token of the clause.</param>
    /// <param name="body">First token of its content.</param>
    /// <param name="end">Token after the clause.</param>
    /// <returns>First token of each part, and whether the parts are conditions.</returns>
    internal (List<int> Parts, bool IsCondition) Divide(int start, int body, int end)
    {
        var parts = new List<int>();
        if (body >= end)
        {
            return (parts, false);
        }

        parts.Add(body);
        var isCondition = body > start && (Conditions.Contains(_tokens[body - 1].In(_sql)) || Is(body - 1, "JOIN"));
        var isBetween = false;
        for (var index = body; index < end; index = Skip(index) + 1)
        {
            isBetween |= Is(index, "BETWEEN");
            if (isCondition ? !isBetween && (Is(index, "AND") || Is(index, "OR")) : Is(index, ","))
            {
                Add(parts, isCondition ? index : After(index, end), end);
            }

            isBetween &= !Is(index, "AND");
        }

        return (parts, isCondition);
    }

    /// <summary>Divides the content of parentheses at its commas.</summary>
    /// <param name="start">First token.</param>
    /// <param name="end">Token after the last one.</param>
    /// <returns>First token of each part.</returns>
    internal List<int> DivideList(int start, int end)
    {
        List<int> parts = [start];
        for (var index = start; index < end; index = Skip(index) + 1)
        {
            if (Is(index, ","))
            {
                Add(parts, After(index, end), end);
            }
        }

        return parts;
    }

    /// <summary>Adds a part that contains something.</summary>
    /// <param name="parts">Destination.</param>
    /// <param name="part">First token of the part.</param>
    /// <param name="end">Token after the last part.</param>
    private static void Add(List<int> parts, int part, int end)
    {
        if (part > parts[^1] && part < end)
        {
            parts.Add(part);
        }
    }

    /// <summary>Passes parentheses.</summary>
    /// <param name="index">Token.</param>
    /// <returns>Their last token, or the same token.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private int Skip(int index) => Math.Max(index, _closing[index]);

    /// <summary>Finds the start of the part after a comma. A comment in the same line belongs to the part before it.</summary>
    /// <param name="index">Comma.</param>
    /// <param name="end">Token after the clause.</param>
    /// <returns>First token of the next part.</returns>
    private int After(int index, int end)
    {
        // Nothing can be written behind a comment that ends with its line, so that the comma starts the next part.
        if (_tokens[index - 1].Kind is CodeTokenKind.Comment)
        {
            return index;
        }

        index++;
        while (index < end && _tokens[index].Kind is CodeTokenKind.Comment && !StartsLine(index))
        {
            index++;
        }

        return index;
    }

    /// <summary>Finds JOIN after words such as LEFT OUTER.</summary>
    /// <param name="index">First word.</param>
    /// <returns>Token JOIN, or -1.</returns>
    private int Join(int index)
    {
        for (var next = index; next < Math.Min(_tokens.Count, index + JoinWords); next++)
        {
            if (Is(next, "JOIN"))
            {
                return next;
            }

            if (!Joins.Contains(_tokens[next].In(_sql)))
            {
                break;
            }
        }

        return -1;
    }

    /// <summary>Reports whether a clause starts at a token.</summary>
    /// <param name="first">First token of the present clause.</param>
    /// <param name="index">Token.</param>
    /// <returns>Whether it starts one.</returns>
    private bool StartsClause(int first, int index)
    {
        if (_tokens[index].Kind is not (CodeTokenKind.Keyword or CodeTokenKind.Function or CodeTokenKind.Word))
        {
            return false;
        }

        return Join(index) > 0 ? !Joins.Contains(_tokens[index - 1].In(_sql)) : Starts.Contains(_tokens[index].In(_sql)) || StartsByContext(first, index);
    }

    /// <summary>Reports whether a clause starts at a word that also has other meanings.</summary>
    /// <param name="first">First token of the present clause.</param>
    /// <param name="index">Token.</param>
    /// <returns>Whether it starts one.</returns>
    private bool StartsByContext(int first, int index) => _tokens[index].In(_sql).ToString().ToUpperInvariant() switch
    {
        "GROUP" or "ORDER" => Is(index + 1, "BY"),
        "FROM" => !Is(index - 1, "DELETE") && !Is(index - 1, "DISTINCT"),
        "EXCEPT" => !Is(index - 1, "*"),
        "SET" => Is(first, "UPDATE"),
        "ON" => Is(index + 1, "CONFLICT") || Is(index + 1, "DUPLICATE"),
        _ => false,
    };
}
