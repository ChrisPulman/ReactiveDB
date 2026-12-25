// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Runtime.CompilerServices;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Editing;
using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.Tests.Data.Editing;

/// <summary>Creates the sides of a comparison and describes differences.</summary>
internal static class Comparison
{
    /// <summary>Creates a side for a ReactiveDB table.</summary>
    /// <param name="snapshot">State.</param>
    /// <param name="table">Table.</param>
    /// <returns>The side.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static CompareSide Side(DatabaseSnapshot snapshot, TableModel table) => CompareSide.FromNamed("the ReactiveDB table", table, SqlDialects.Native, snapshot.QuerySql);

    /// <summary>Creates a side for a table of a relational source.</summary>
    /// <param name="source">Source.</param>
    /// <param name="table">Table.</param>
    /// <returns>The side.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static CompareSide Side(RelationalSource source, TableModel table) =>
        CompareSide.FromServer("the server table", table, source.Database, source.Provider, source.Dialect, ProviderCell.Read);

    /// <summary>Creates a side for rows in memory, which are returned in their own order.</summary>
    /// <param name="label">Name in messages.</param>
    /// <param name="table">Definition.</param>
    /// <param name="count">Number of rows.</param>
    /// <param name="row">Creates a row from its position.</param>
    /// <returns>The side.</returns>
    internal static CompareSide Side(string label, TableModel table, int count, Func<int, object?[]> row)
    {
        return new(label, table, null, (_, cancellationToken) => ReadAsync(cancellationToken));

        async IAsyncEnumerable<object?[]> ReadAsync([EnumeratorCancellation] CancellationToken cancellationToken)
        {
            await Task.CompletedTask.WaitAsync(cancellationToken);
            for (var index = 0; index < count; index++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                yield return row(index);
            }
        }
    }

    /// <summary>Collects the differences.</summary>
    /// <param name="comparer">Comparison.</param>
    /// <returns>Differences in key order.</returns>
    internal static async Task<List<RowDifference>> ListAsync(RowComparer comparer)
    {
        var differences = new List<RowDifference>();
        await foreach (var difference in comparer.CompareAsync(CancellationToken.None))
        {
            differences.Add(difference);
        }

        return differences;
    }

    /// <summary>Describes the differences between two sides.</summary>
    /// <param name="left">Left side.</param>
    /// <param name="right">Right side.</param>
    /// <param name="key">Key columns, or none for the key of the tables.</param>
    /// <returns>Differences separated by semicolons, each with its first value and the changed columns.</returns>
    internal static async Task<string> TextAsync(CompareSide left, CompareSide right, params string[] key)
    {
        using var comparer = new RowComparer(left, right, key.Length == 0 ? null : key);
        var differences = await ListAsync(comparer);
        return TestRows.Generate(differences.Count, "; ", index => Text(comparer, differences[index]));
    }

    /// <summary>Describes the numbers of a comparison.</summary>
    /// <param name="counts">Numbers.</param>
    /// <returns>All numbers.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static string Text(in CompareCounts counts) => string.Create(
        CultureInfo.InvariantCulture,
        $"{counts.Left} and {counts.Right}: {counts.Added} added, {counts.Removed} removed, {counts.Changed} changed, {counts.Same} same");

    /// <summary>Describes one difference.</summary>
    /// <param name="comparer">Comparison.</param>
    /// <param name="difference">Difference.</param>
    /// <returns>Its text.</returns>
    private static string Text(RowComparer comparer, RowDifference difference)
    {
        var first = CellText.Format((difference.Left ?? difference.Right)![0]);
        return difference.Kind is DifferenceKind.Changed
            ? $"{first} changed {TestRows.Generate(difference.Columns.Count, ",", index => comparer.Columns[difference.Columns[index]].Name)}"
            : $"{first} {(difference.Kind is DifferenceKind.Added ? "added" : "removed")}";
    }
}
