// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.State.Design;

/// <summary>Moves SQL text to another schema and compares its meaning.</summary>
internal static class StructureText
{
    /// <summary>Tokens of a value in parentheses.</summary>
    private const int EnclosedLength = 3;

    /// <summary>Replaces the schema in front of names.</summary>
    /// <param name="sql">Text.</param>
    /// <param name="from">Schema that is replaced, or null.</param>
    /// <param name="to">New schema, or null.</param>
    /// <param name="dialect">Rules of the source that runs the text.</param>
    /// <returns>The text.</returns>
    internal static string Move(string sql, string? from, string? to, ISqlDialect dialect)
    {
        if (from is null || to is null || from == to)
        {
            return sql;
        }

        var result = new StringBuilder(sql.Length);
        var copied = 0;
        var tokens = StoredToken.Read(sql);
        for (var index = 0; index + 1 < tokens.Count; index++)
        {
            var token = tokens[index];
            var isSchema = token.IsName && token.Text == from && tokens[index + 1].IsSymbol(".") && (index == 0 || !tokens[index - 1].IsSymbol("."));
            if (!isSchema)
            {
                continue;
            }

            _ = result.Append(sql, copied, token.Start - copied).Append(dialect.Column(to));
            copied = token.End;
        }

        return result.Append(sql, copied, sql.Length - copied).ToString();
    }

    /// <summary>Compares two texts. Space, comments, quotes around names and parentheses around one value do not count.</summary>
    /// <param name="left">First text, or null.</param>
    /// <param name="right">Second text, or null.</param>
    /// <returns>Whether they mean the same.</returns>
    internal static bool IsSame(string? left, string? right) => left == right || Normalize(left).Equals(Normalize(right), StringComparison.Ordinal);

    /// <summary>Writes a text in one form.</summary>
    /// <param name="sql">Text, or null.</param>
    /// <returns>The words with one space between them.</returns>
    private static string Normalize(string? sql)
    {
        var words = new List<string>();
        foreach (var token in StoredToken.Read(sql?.TrimEnd().TrimEnd(';') ?? string.Empty))
        {
            words.Add(token.Kind is StoredTokenKind.Literal or StoredTokenKind.Quoted ? token.Text : token.Text.ToLowerInvariant());
            Unwrap(words);
        }

        return string.Join(' ', words);
    }

    /// <summary>Removes the parentheses around the last value. Those of a function call follow a name and stay.</summary>
    /// <param name="words">Words so far.</param>
    private static void Unwrap(List<string> words)
    {
        if (words is not [.., "(", _, ")"] || (words is [.., { Length: > 0 } before, _, _, _] && char.IsLetterOrDigit(before[^1])))
        {
            return;
        }

        words.RemoveAt(words.Count - 1);
        words.RemoveAt(words.Count - EnclosedLength + 1);
    }
}
