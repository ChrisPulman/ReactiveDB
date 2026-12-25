// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Files;

namespace ReactiveDB.UI.Tests.Data.Files;

/// <summary>Writes descriptions of files as compact text.</summary>
internal static class ReportText
{
    /// <summary>Joins the titles of the lists.</summary>
    /// <param name="report">Description.</param>
    /// <returns>Titles separated by commas.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static string Titles(FileReport report) => string.Join(',', Array.ConvertAll(report.All, static list => list.Title));

    /// <summary>Joins the values of one column.</summary>
    /// <param name="report">Description.</param>
    /// <param name="title">List.</param>
    /// <param name="column">Title of the column.</param>
    /// <returns>Values separated by commas.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static string Column(FileReport report, string title, string column) => Column(Find(report, title), column);

    /// <summary>Joins the values of one column.</summary>
    /// <param name="list">List.</param>
    /// <param name="column">Title of the column.</param>
    /// <returns>Values separated by commas.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static string Column(FileList list, string column)
    {
        var index = Array.IndexOf(list.Columns, column);
        return string.Join(',', Array.ConvertAll(list.Rows, row => CellText.Format(row[index])));
    }

    /// <summary>Gets a value of the overview.</summary>
    /// <param name="report">Description.</param>
    /// <param name="name">Property.</param>
    /// <returns>The value as text, or null when it is missing.</returns>
    internal static string? Fact(FileReport report, string name) => Array.Find(report.All[0].Rows, row => row[0] as string == name) is { } found ? CellText.Format(found[1]) : null;

    /// <summary>Reads a list that is loaded on demand.</summary>
    /// <param name="report">Description.</param>
    /// <param name="title">List.</param>
    /// <returns>The complete list.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static Task<FileList> LoadAsync(FileReport report, string title) => Find(report, title).Load!(new Progress<string>(), CancellationToken.None);

    /// <summary>Finds a list.</summary>
    /// <param name="report">Description.</param>
    /// <param name="title">Title.</param>
    /// <returns>The list.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static FileList Find(FileReport report, string title) => Array.Find(report.All, list => list.Title == title)!;
}
