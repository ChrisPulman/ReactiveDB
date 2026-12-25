// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data;

/// <summary>Part of a script that is sent to a relational source at once.</summary>
/// <param name="Sql">Text of one or more statements.</param>
/// <param name="IsQuery">Whether it is a single query without side effects, so that unread rows can be abandoned.</param>
/// <param name="Repeat">Number of executions.</param>
internal sealed record ProviderUnit(string Sql, bool IsQuery, int Repeat = 1)
{
    /// <summary>First words of statements that describe instead of selecting rows.</summary>
    private static readonly HashSet<string>.AlternateLookup<ReadOnlySpan<char>> PlanWords = ProviderScript.Words(["EXPLAIN", "ANALYZE", "DESCRIBE", "DESC"]);

    /// <summary>First word of statements that change a table definition.</summary>
    private static readonly HashSet<string>.AlternateLookup<ReadOnlySpan<char>> AlterationWords = ProviderScript.Words(["ALTER"]);

    /// <summary>Gets a value indicating whether the statement shows how another one runs.</summary>
    internal bool IsPlan => StartsWith(PlanWords);

    /// <summary>Gets a value indicating whether the statement changes a table definition. SQLite reports internal columns for some of them.</summary>
    internal bool IsAlteration => StartsWith(AlterationWords);

    /// <summary>Compares the first word.</summary>
    /// <param name="candidates">Expected words.</param>
    /// <returns>Whether one of them matches.</returns>
    private bool StartsWith(HashSet<string>.AlternateLookup<ReadOnlySpan<char>> candidates)
    {
        var words = new SqlWords(Sql);
        return words.MoveNext() && candidates.Contains(words.Current);
    }
}
