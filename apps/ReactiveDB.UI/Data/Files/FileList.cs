// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Editing;
using ReactiveDB.UI.Data.Files.Lake;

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
    internal IReadOnlyList<LakePoint> Points { get; init; } = [];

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

    /// <summary>Finds a row of an earlier reading of this list: the same state of a lake table, the same values, or else the same name in the first column.</summary>
    /// <param name="earlier">Earlier reading.</param>
    /// <param name="index">Position of the row in it.</param>
    /// <returns>Its position now, or -1 when it does not exist any more.</returns>
    internal int Find(FileList earlier, int index)
    {
        if ((uint)index >= (uint)earlier.Rows.Length)
        {
            return -1;
        }

        if (earlier.Points.Count != 0)
        {
            return Find(Points, earlier.Points[index]);
        }

        var values = earlier.Rows[index];
        var length = Math.Max(Columns.Length, earlier.Columns.Length);
        if (index < Rows.Length && ValueComparer.SameRow(Rows[index], values, length))
        {
            return index;
        }

        var same = Array.FindIndex(Rows, row => ValueComparer.SameRow(row, values, length));
        return same >= 0 ? same : Array.FindIndex(Rows, row => ValueComparer.Same(ValueComparer.At(row, 0), ValueComparer.At(values, 0)));
    }

    /// <summary>Finds a state of a lake table.</summary>
    /// <param name="points">States.</param>
    /// <param name="point">Wanted state.</param>
    /// <returns>Its position, or -1.</returns>
    private static int Find(IReadOnlyList<LakePoint> points, LakePoint point)
    {
        for (var index = 0; index < points.Count; index++)
        {
            if (points[index] == point)
            {
                return index;
            }
        }

        return -1;
    }
}
