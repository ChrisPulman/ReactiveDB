// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Schema;

/// <summary>Reads the expressions and condition of a stored CREATE INDEX statement.</summary>
internal sealed class IndexText
{
    /// <summary>Terms between the parentheses, without directions.</summary>
    private readonly List<string> _parts = [];

    /// <summary>Initializes a new instance of the <see cref="IndexText"/> class.</summary>
    /// <param name="sql">CREATE INDEX statement, or null.</param>
    internal IndexText(string? sql)
    {
        Sql = sql;
        var tokens = StoredToken.Read(sql ?? string.Empty);
        var open = tokens.FindIndex(static token => token.IsSymbol(StoredToken.Open));
        if (open < 0)
        {
            return;
        }

        var close = StoredToken.Closing(tokens, open);
        var start = open + 1;
        for (var index = start; index <= close; index++)
        {
            if (index == close || tokens[index].IsSymbol(","))
            {
                _parts.Add(Term(sql!, tokens, start, index));
                start = index + 1;
            }
            else if (tokens[index].IsSymbol(StoredToken.Open))
            {
                index = StoredToken.Closing(tokens, index);
            }
        }

        if (close + 1 < tokens.Count && tokens[close + 1].Is("WHERE"))
        {
            Filter = SqlExpression.Unwrap(sql![tokens[close + 1].End..]);
        }
    }

    /// <summary>Gets the statement.</summary>
    internal string? Sql { get; }

    /// <summary>Gets the condition of a partial index, or null.</summary>
    internal string? Filter { get; }

    /// <summary>Finds a term.</summary>
    /// <param name="index">Position in the index.</param>
    /// <returns>The expression, or an empty string.</returns>
    internal string Part(int index) => index < _parts.Count ? _parts[index] : string.Empty;

    /// <summary>Copies a term without its direction.</summary>
    /// <param name="sql">Statement.</param>
    /// <param name="tokens">Tokens of the statement.</param>
    /// <param name="start">First token.</param>
    /// <param name="end">Token after the last one.</param>
    /// <returns>The expression.</returns>
    private static string Term(string sql, List<StoredToken> tokens, int start, int end)
    {
        var last = end - 1;
        if (last > start && (tokens[last].Is("ASC") || tokens[last].Is("DESC")))
        {
            last--;
        }

        return last < start ? string.Empty : sql[tokens[start].Start..tokens[last].End];
    }
}
