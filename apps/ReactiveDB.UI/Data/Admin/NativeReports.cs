// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Editing;
using ReactiveDB.UI.Data.Native;
using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.Data.Admin;

/// <summary>Lists about a ReactiveDB database that need more than one query.</summary>
internal static class NativeReports
{
    /// <summary>Title of the estimated size.</summary>
    internal const string EstimatedSize = "Estimated size";

    /// <summary>Title of the rows that a comparison found only in the newer state.</summary>
    internal const string Added = "Added";

    /// <summary>Title of the rows that a comparison found only in the older state.</summary>
    internal const string Removed = "Removed";

    /// <summary>Title of the rows whose values differ.</summary>
    internal const string Changed = "Changed";

    /// <summary>Kind of a version that is stored completely.</summary>
    internal const string BaseVersion = "Complete file";

    /// <summary>Rows read to estimate the size of a table.</summary>
    private const int SampleRows = 200;

    /// <summary>Most tables whose size is estimated.</summary>
    private const int SampledTables = 200;

    /// <summary>Characters that the file format adds to each value.</summary>
    private const int ValueOverhead = 3;

    /// <summary>Lists tables with an estimate of their size in the file.</summary>
    /// <param name="snapshot">State of the database.</param>
    /// <param name="cancellationToken">Stops the queries.</param>
    /// <returns>Tables with the most rows first.</returns>
    internal static async Task<AdminTable> TablesAsync(DatabaseSnapshot snapshot, CancellationToken cancellationToken)
    {
        var table = await NativeQueries.Tables.ReadAsync(snapshot, cancellationToken).ConfigureAwait(false);
        var rows = new object?[table.Rows.Length][];
        for (var index = 0; index < rows.Length; index++)
        {
            var row = table.Row(index);
            var count = row.Whole(AdminNames.Rows) ?? 0;
            var item = new CatalogItem(CatalogKind.Table, row.Text(AdminNames.Table), row.Text(AdminNames.Schema));
            long? size = index < SampledTables ? (long)(await RowSizeAsync(snapshot, item, cancellationToken).ConfigureAwait(false) * count) : null;
            rows[index] = [.. table.Rows[index], size];
        }

        return new([.. table.Columns, new(EstimatedSize, AdminFormat.Size)], rows) { Note = table.Note };
    }

    /// <summary>Lists superfluous indexes.</summary>
    /// <param name="snapshot">State of the database.</param>
    /// <param name="cancellationToken">Stops the query.</param>
    /// <returns>Indexes that can be removed.</returns>
    internal static async Task<AdminTable> IndexAdviceAsync(DatabaseSnapshot snapshot, CancellationToken cancellationToken)
    {
        var table = await NativeQueries.Indexes.ReadAsync(snapshot, cancellationToken).ConfigureAwait(false);
        var indexes = new AdminIndex[table.Rows.Length];
        for (var position = 0; position < indexes.Length; position++)
        {
            var row = table.Row(position);
            var name = row.Text(AdminNames.Index);
            indexes[position] = new(
                row.Text(AdminNames.Schema),
                row.Text(AdminNames.Table),
                name,
                row.Text(AdminNames.Columns).Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries),
                row.Flag("Unique"),
                name.Length == 0) { IsLookup = true, Method = new IndexText(row.Text(NativeQueries.Statement)).Filter ?? string.Empty };
        }

        return IndexAdvice.Find(indexes);
    }

    /// <summary>Lists the database of a session and those attached to it.</summary>
    /// <param name="session">Source.</param>
    /// <returns>One row for each database.</returns>
    internal static AdminTable Databases(NativeSession session)
    {
        var rows = new List<object?[]> { Describe("This database", session.Store, session.IsReadOnly, session.Location) };
        foreach (var attachment in session.Attachments.Items.Values)
        {
            rows.Add(Describe(attachment.Alias, attachment.Store, attachment.IsReadOnly, attachment.Location));
        }

        return new(
            [
                new(AdminNames.Name), new("Read-only", AdminFormat.YesNo), new(AdminNames.Version, AdminFormat.Id), new("File", AdminFormat.Size), new("Change log", AdminFormat.Size),
                new("Commits in the log"), new(AdminNames.Path),
            ],
            [.. rows]);
    }

    /// <summary>Lists the states that the change log can bring back.</summary>
    /// <param name="session">Source.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>Versions, newest first.</returns>
    internal static async Task<AdminTable> VersionsAsync(NativeSession session, CancellationToken cancellationToken)
    {
        var versions = session.Store.Path is { } path && File.Exists(path)
            ? await NativeMaintenance.VersionsAsync(path, cancellationToken).ConfigureAwait(false)
            : [];
        var rows = new object?[versions.Count][];
        for (var index = 0; index < rows.Length; index++)
        {
            var version = versions[index];
            rows[index] = [version.Version, version.Saved, version.Bytes, version.IsBase ? BaseVersion : "Change"];
        }

        return new([new(AdminNames.Version, AdminFormat.Id), new(AdminNames.Saved, AdminFormat.Time), new(AdminNames.Size, AdminFormat.Size), new(AdminNames.Kind)], rows);
    }

    /// <summary>Lists the snapshots that the user took.</summary>
    /// <param name="session">Source.</param>
    /// <returns>Snapshots, newest first.</returns>
    internal static AdminTable Snapshots(NativeSession session)
    {
        var current = session.Snapshot.Version;
        var rows = new List<object?[]>();
        foreach (var pin in session.Pins.Items)
        {
            rows.Add([pin.Name, pin.Created, pin.Snapshot.Version, current - pin.Snapshot.Version]);
        }

        return new([new(AdminNames.Name), new("Taken", AdminFormat.Time), new(AdminNames.Version, AdminFormat.Id), new("Commits since then")], [.. rows]);
    }

    /// <summary>Compares two states of a database table by table.</summary>
    /// <param name="before">Older state.</param>
    /// <param name="after">Newer state.</param>
    /// <param name="cancellationToken">Stops the comparison.</param>
    /// <returns>One row for each table that differs.</returns>
    internal static async Task<AdminTable> CompareAsync(DatabaseSnapshot before, DatabaseSnapshot after, CancellationToken cancellationToken)
    {
        var old = await TableNamesAsync(before, cancellationToken).ConfigureAwait(false);
        var present = await TableNamesAsync(after, cancellationToken).ConfigureAwait(false);
        var rows = new List<object?[]>();
        foreach (var (name, count) in old)
        {
            if (!present.ContainsKey(name))
            {
                rows.Add([name.Schema, name.Table, "Dropped", count, null, null, count, null]);
            }
        }

        foreach (var (name, count) in present)
        {
            if (!old.TryGetValue(name, out var earlier))
            {
                rows.Add([name.Schema, name.Table, "New", null, count, count, null, null]);
            }
            else if (await CompareTableAsync(before, after, name, cancellationToken).ConfigureAwait(false) is { Added: var added, Removed: var removed, Changed: var changed }
                && added + removed + changed != 0)
            {
                rows.Add([name.Schema, name.Table, "Changed rows", earlier, count, added, removed, changed]);
            }
        }

        return new(
            [
                new(AdminNames.Schema), new(AdminNames.Table), new(AdminNames.State), new("Rows then"), new("Rows now"), new(Added), new(Removed), new(Changed),
            ],
            [.. rows]);
    }

    /// <summary>Describes one database.</summary>
    /// <param name="name">Name used in SQL, or a description.</param>
    /// <param name="store">Database.</param>
    /// <param name="isReadOnly">Whether changes are refused.</param>
    /// <param name="location">Path or description.</param>
    /// <returns>Values of the list of databases.</returns>
    private static object?[] Describe(string name, NativeStore store, bool isReadOnly, string location)
    {
        var (bytes, segments) = store.Path is null ? (0, 0) : DatabaseFiles.Measure(store.Path);
        long? file = File.Exists(store.Path) ? new FileInfo(store.Path).Length : null;
        return [name, isReadOnly, store.Current.Version, file, bytes, segments, location];
    }

    /// <summary>Compares the rows of one table. A table whose columns changed is compared by its common columns.</summary>
    /// <param name="before">Older state.</param>
    /// <param name="after">Newer state.</param>
    /// <param name="name">Table.</param>
    /// <param name="cancellationToken">Stops the comparison.</param>
    /// <returns>Numbers of differences.</returns>
    private static async Task<CompareCounts> CompareTableAsync(DatabaseSnapshot before, DatabaseSnapshot after, (string Schema, string Table) name, CancellationToken cancellationToken)
    {
        var item = new CatalogItem(CatalogKind.Table, name.Table, name.Schema);
        var left = await DescribeAsync(before, item, cancellationToken).ConfigureAwait(false);
        var right = await DescribeAsync(after, item, cancellationToken).ConfigureAwait(false);
        if (left.RowKey.Count + right.RowKey.Count == 0)
        {
            return await RowBag.CompareAsync(before, after, SqlDialects.Native.Relation(item), cancellationToken).ConfigureAwait(false);
        }

        using var comparer = new RowComparer(
            CompareSide.FromNamed("then", left, SqlDialects.Native, before.QuerySql),
            CompareSide.FromNamed("now", right, SqlDialects.Native, after.QuerySql));
        await foreach (var _ in comparer.CompareAsync(cancellationToken).ConfigureAwait(false))
        {
            // The comparer counts the differences while they are read.
        }

        return comparer.Counts.Value;
    }

    /// <summary>Reads the definition of a table in one state.</summary>
    /// <param name="snapshot">State.</param>
    /// <param name="item">Table.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>The definition.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static ValueTask<TableModel> DescribeAsync(DatabaseSnapshot snapshot, CatalogItem item, CancellationToken cancellationToken) =>
        NativeCatalog.Create(() => [CatalogDatabase.From(null, true, snapshot)]).DescribeAsync(item, cancellationToken);

    /// <summary>Lists the tables of one state with their numbers of rows.</summary>
    /// <param name="snapshot">State.</param>
    /// <param name="cancellationToken">Stops the query.</param>
    /// <returns>Rows by table.</returns>
    private static async Task<Dictionary<(string Schema, string Table), long>> TableNamesAsync(DatabaseSnapshot snapshot, CancellationToken cancellationToken)
    {
        var table = await NativeQueries.Tables.ReadAsync(snapshot, cancellationToken).ConfigureAwait(false);
        var names = new Dictionary<(string Schema, string Table), long>(table.Rows.Length);
        for (var index = 0; index < table.Rows.Length; index++)
        {
            var row = table.Row(index);
            names[(row.Text(AdminNames.Schema), row.Text(AdminNames.Table))] = row.Whole(AdminNames.Rows) ?? 0;
        }

        return names;
    }

    /// <summary>Estimates the size of a row in the file from the first rows of a table.</summary>
    /// <param name="snapshot">State of the database.</param>
    /// <param name="item">Table.</param>
    /// <param name="cancellationToken">Stops the query.</param>
    /// <returns>Average number of characters.</returns>
    private static async Task<double> RowSizeAsync(DatabaseSnapshot snapshot, CatalogItem item, CancellationToken cancellationToken)
    {
        long characters = 0;
        var rows = 0;
        var sql = $"SELECT * FROM {SqlDialects.Native.Relation(item)} LIMIT {SampleRows}";
        await foreach (var row in snapshot.QuerySql(sql, cancellationToken).ConfigureAwait(false))
        {
            rows++;
            foreach (var value in row.Values)
            {
                characters += ValueOverhead + (value is string text ? text.Length : CellText.Format(value).Length);
            }
        }

        return rows == 0 ? 0 : (double)characters / rows;
    }
}
