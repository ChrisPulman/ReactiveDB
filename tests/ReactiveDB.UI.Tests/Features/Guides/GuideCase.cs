// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Guides;
using ReactiveDB.UI.Tests.Data.Guides;

namespace ReactiveDB.UI.Tests.Features.Guides;

/// <summary>A task with some changed choices and the rows that it has to return.</summary>
/// <param name="Text">Identity of the task, a colon and the changed choices.</param>
/// <param name="Expected">Rows separated by semicolons and values by vertical bars.</param>
/// <param name="Last">Number of last columns that are compared after the first one, or zero for all.</param>
internal sealed record GuideCase(string Text, string Expected, int Last = 0)
{
    /// <summary>Gets the identity of the task.</summary>
    internal string Task => Text[..Text.IndexOf(':', StringComparison.Ordinal)];

    /// <summary>Gets the changed choices.</summary>
    internal string Chosen => Text[(Text.IndexOf(':', StringComparison.Ordinal) + 1)..];

    /// <summary>Gets the sources for which the case applies.</summary>
    internal SqlFlavor Flavors { get; init; } = SqlFlavor.All;

    /// <summary>Selects the compared columns and shortens their numbers.</summary>
    /// <param name="rows">Rows as text.</param>
    /// <returns>The first and the last columns of each row.</returns>
    internal string Cut(string rows)
    {
        var lines = rows.Split(';');
        for (var index = 0; index < lines.Length; index++)
        {
            var cells = Array.ConvertAll(lines[index].Split('|'), GuideNumbers.Shorten);
            lines[index] = string.Join('|', Last == 0 || cells.Length <= Last ? cells : [cells[0], .. cells.AsSpan(cells.Length - Last)]);
        }

        return string.Join(';', lines);
    }
}
