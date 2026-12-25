// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Admin;
using ReactiveDB.UI.Shell;

namespace ReactiveDB.UI.Views.Admin;

/// <summary>A list about a source that loads on its own.</summary>
/// <param name="Id">Identity, unique for a source.</param>
/// <param name="Title">Name on the selector.</param>
/// <param name="Text">One sentence about the content.</param>
/// <param name="Load">Reads the rows on a worker. The first argument is the selected choice, or null.</param>
internal sealed record AdminReport(string Id, string Title, string Text, Func<object?, CancellationToken, Task<AdminTable>> Load)
{
    /// <summary>Gets the actions on a row or on the whole list.</summary>
    internal IReadOnlyList<AdminAction> Actions { get; init; } = [];

    /// <summary>Gets the text shown when the list has no rows.</summary>
    internal string Empty { get; init; } = "Nothing to show.";

    /// <summary>Gets the number of leading columns that identify a row, so that the selection survives a refresh.</summary>
    internal int Keys { get; init; } = 1;

    /// <summary>Gets the time between refreshes while the list is visible, or null when it only refreshes on demand.</summary>
    internal TimeSpan? Every { get; init; }

    /// <summary>Gets a value indicating whether the list takes long to read, so that it is only read again on demand or after work on the source.</summary>
    internal bool IsSlow { get; init; }

    /// <summary>Gets the function that numbers the state of the source, so that a list that takes long also follows changes without work of their own, or null when the source has no number.</summary>
    internal Func<long>? Version { get; init; }

    /// <summary>Gets the name of a choice that the list needs, such as a table, or an empty string.</summary>
    internal string ChoiceName { get; init; } = string.Empty;

    /// <summary>Gets the function that reads the values of the choice, or null when the list needs none.</summary>
    internal Func<CancellationToken, Task<IReadOnlyList<FormChoice>>>? Choices { get; init; }

    /// <summary>Gets the text shown when there is nothing to choose.</summary>
    internal string NoChoice { get; init; } = "Nothing to show.";
}
