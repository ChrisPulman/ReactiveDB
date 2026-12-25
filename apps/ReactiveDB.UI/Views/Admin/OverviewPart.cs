// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Views.Admin;

/// <summary>A part of the overview of a source that loads on its own.</summary>
/// <param name="Title">Heading.</param>
/// <param name="Load">Reads the content on a worker.</param>
internal sealed record OverviewPart(string Title, Func<CancellationToken, Task<OverviewContent>> Load)
{
    /// <summary>Gets the list with all rows, or an empty string.</summary>
    internal string Report { get; init; } = string.Empty;

    /// <summary>Gets a value indicating whether the part uses the full width.</summary>
    internal bool IsWide { get; init; }

    /// <summary>Gets the action of a row, or null when rows cannot be opened.</summary>
    internal AdminAction? Open { get; init; }
}
