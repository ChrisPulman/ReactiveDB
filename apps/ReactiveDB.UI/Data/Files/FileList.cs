// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Files;

/// <summary>One list in the details of a file, such as its row groups.</summary>
/// <param name="Title">Name in the list selector.</param>
/// <param name="Columns">Column names.</param>
/// <param name="Rows">Rows in column order.</param>
internal sealed record FileList(string Title, string[] Columns, object?[][] Rows)
{
    /// <summary>Most rows of one list.</summary>
    internal const int MaximumRows = 100_000;

    /// <summary>Gets a remark below the list, such as why it is not complete.</summary>
    internal string Note { get; init; } = string.Empty;

    /// <summary>Gets a function that reads the rows when the user selects the list, or null when they are known.</summary>
    internal Func<IProgress<string>, CancellationToken, Task<FileList>>? Load { get; init; }

    /// <summary>Gets a state of a lake table for each row, which can be opened, or an empty list.</summary>
    internal IReadOnlyList<Lake.LakePoint> Points { get; init; } = [];

    /// <summary>Describes a list whose rows are read later.</summary>
    /// <param name="title">Name in the list selector.</param>
    /// <param name="load">Reads the rows.</param>
    /// <returns>The list without rows.</returns>
    internal static FileList Later(string title, Func<IProgress<string>, CancellationToken, Task<FileList>> load) => new(title, [], []) { Load = load };

    /// <summary>Creates the remark of a list that was cut off.</summary>
    /// <param name="count">Number of rows that exist.</param>
    /// <param name="thing">Singular noun.</param>
    /// <returns>The remark, or an empty string when the list is complete.</returns>
    internal static string Limit(long count, string thing) => count > MaximumRows ? $"The first {MaximumRows:N0} of {State.StatusText.Count(count, thing)}." : string.Empty;
}
