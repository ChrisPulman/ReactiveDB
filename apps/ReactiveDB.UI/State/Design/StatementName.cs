// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.State.Design;

/// <summary>Finds and changes the name in a statement that creates a trigger or routine.</summary>
internal static class StatementName
{
    /// <summary>Words before the name.</summary>
    private static readonly string[] Kinds = ["TRIGGER", "FUNCTION", "PROCEDURE", "MACRO"];

    /// <summary>Gets the name that a statement creates.</summary>
    /// <param name="statement">CREATE statement.</param>
    /// <returns>The name without its schema, or null when there is none.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static string? Find(string statement) => Locate(statement)?.Name;

    /// <summary>Changes the name that a statement creates.</summary>
    /// <param name="statement">CREATE statement.</param>
    /// <param name="name">New name as SQL text.</param>
    /// <returns>The changed statement.</returns>
    /// <exception cref="ArgumentException">The statement has no name.</exception>
    internal static string Replace(string statement, string name)
    {
        var (_, start, end) = Locate(statement) ?? throw new ArgumentException("The stored statement has no name that can be changed.");
        return $"{statement[..start]}{name}{statement[end..]}";
    }

    /// <summary>Finds the last part of the name.</summary>
    /// <param name="statement">CREATE statement.</param>
    /// <returns>The name and its place, or null.</returns>
    private static (string Name, int Start, int End)? Locate(string statement)
    {
        var tokens = new SqlTokens(statement);
        if (!TokenSearch.Reach(ref tokens, Kinds) || !TokenSearch.Skip(ref tokens, "IF", "NOT", "EXISTS"))
        {
            return null;
        }

        var place = (tokens.Name, tokens.Start, tokens.End);
        while (tokens.MoveNext() && tokens.Is(".") && tokens.MoveNext())
        {
            place = (tokens.Name, tokens.Start, tokens.End);
        }

        return place;
    }
}
