// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Native;
using ReactiveDB.UI.Data.Results;

namespace ReactiveDB.UI.State;

/// <summary>What one statement of a script did.</summary>
/// <param name="Sql">Statement, or the whole script when the source runs it as one unit.</param>
/// <param name="Rows">Received rows, or null for a command.</param>
/// <param name="Affected">Rows changed by a command.</param>
/// <param name="Message">Text of the source or a note about missing rows, or null.</param>
/// <param name="Truncated">Whether more rows were available.</param>
/// <param name="Duration">Time spent, or null while rows arrive.</param>
internal sealed record QueryOutcome(string Sql, ResultPages? Rows, long Affected, string? Message = null, bool Truncated = false, TimeSpan? Duration = null)
{
    /// <summary>First words of statements that change rows.</summary>
    private static readonly HashSet<string>.AlternateLookup<ReadOnlySpan<char>> Changes = NativeWords.Lookup("INSERT", "UPDATE", "DELETE", "MERGE", "REPLACE", "WITH", "COPY", "LOAD");

    /// <summary>Gets a value indicating whether a failure or the user ended the statement before all of its rows were received.</summary>
    internal bool IsStopped { get; init; }

    /// <summary>Gets a value indicating whether every row of the statement was received, so that the rows can be saved or copied as the whole result.</summary>
    internal bool IsWhole => this is { Rows: not null, Duration: not null, IsStopped: false, Truncated: false };

    /// <summary>Gets one line that describes the outcome.</summary>
    internal string Summary => (Duration, IsStopped) switch
    {
        (null, _) => Work,
        ({ } duration, true) => $"Stopped after {StatusText.Duration(duration)}, {Work} received",
        ({ } duration, false) => $"{Work} in {StatusText.Duration(duration)}",
    };

    /// <summary>Gets what the statement did, without its duration.</summary>
    internal string Work => Rows is { } rows ? $"{(Truncated ? "First " : string.Empty)}{StatusText.Rows(rows.Count)}" : Change();

    /// <summary>Describes a command.</summary>
    /// <returns>Number of changed rows, unless the statement does not change any.</returns>
    private string Change()
    {
        var words = new SqlWords(Sql);
        var changesRows = Affected != 0 || (words.MoveNext() && Changes.Contains(words.Current));
        return changesRows ? $"{StatusText.Rows(Affected)} changed" : "Done";
    }
}
