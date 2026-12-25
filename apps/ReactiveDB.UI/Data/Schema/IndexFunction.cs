// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Schema;

/// <summary>A part of an index that is one function of one column, such as <c>lower(name)</c>.</summary>
/// <param name="Name">Function name in capitals.</param>
/// <param name="Column">Column name.</param>
internal sealed record IndexFunction(string Name, string Column)
{
    /// <summary>Words of a function and its column without parentheses.</summary>
    private const int Length = 2;

    /// <summary>Words and signs with the conversion to text that PostgreSQL adds.</summary>
    private const int ConvertedLength = 5;

    /// <summary>Reads a part in the spelling of any engine.</summary>
    /// <param name="part">Column, function or expression without a direction.</param>
    /// <returns>The function, or null when the part is something else.</returns>
    internal static IndexFunction? Parse(string part)
    {
        var tokens = StoredToken.Read(part);
        if (tokens.Count <= Length || !tokens[0].IsName || !tokens[1].IsSymbol(StoredToken.Open) || StoredToken.Closing(tokens, 1) != tokens.Count - 1)
        {
            return null;
        }

        _ = tokens.RemoveAll(static token => token.IsSymbol(StoredToken.Open) || token.IsSymbol(StoredToken.Close));
        var isConverted = tokens.Count == ConvertedLength && tokens[Length].IsSymbol(":") && tokens[^1].Is("TEXT");
        return (tokens.Count == Length || isConverted) && tokens[1].IsName ? new(tokens[0].Text.ToUpperInvariant(), tokens[1].Text) : null;
    }

    /// <summary>Writes the function.</summary>
    /// <param name="column">SQL name of the column.</param>
    /// <returns>The expression.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal string Write(string column) => $"{Name}({column})";
}
