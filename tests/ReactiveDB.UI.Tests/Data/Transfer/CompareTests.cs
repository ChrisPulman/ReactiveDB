// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Editing;
using ReactiveDB.UI.Data.Results;
using ReactiveDB.UI.Data.Transfer;

namespace ReactiveDB.UI.Tests.Data.Transfer;

/// <summary>Checks comparisons of tables, versions and queries of different sources.</summary>
public sealed class CompareTests
{
    /// <summary>First state of the table.</summary>
    private const string Before = """
        CREATE TABLE stock (id INTEGER PRIMARY KEY, name VARCHAR(40), price DECIMAL(10,2), changed DATE);
        INSERT INTO stock VALUES (1, 'one', 1.50, DATE '2026-01-31'), (2, 'two', 2, NULL), (3, 'three', 3, NULL), (4, 'four', 4, NULL);
        """;

    /// <summary>Reads the table in order.</summary>
    private const string All = "SELECT id, name, price, changed FROM stock ORDER BY id";

    /// <summary>Compared table.</summary>
    private const string Stock = "stock";

    /// <summary>Copies a table to every adapter, changes the copy, finds the differences and removes them on one side and then on the other.</summary>
    /// <param name="adapter">Source of the second table.</param>
    /// <returns>Completion of the test.</returns>
    [Test]
    [Arguments(Servers.Sqlite)]
    [Arguments(Servers.PostgreSql)]
    [Arguments(Servers.MySql)]
    [Arguments(Servers.SqlServer)]
    public async Task DifferencesAreFoundAndApplied(string adapter)
    {
        if (await Servers.TryOpenAsync(adapter) is not { } scope)
        {
            return;
        }

        await using var closing = scope;
        await using var source = SourceFactory.CreateMemory(1);
        _ = await source.ExecuteAsync(Before, CancellationToken.None);
        var item = new CatalogItem(CatalogKind.Table, Stock);
        var copy = item with { Schema = scope.Schema };
        _ = await CopyRun.RunAsync(new(source, [item], scope.Session, scope.Schema, ExistingTables.Stop, true, false), new Progress<ReactiveDB.UI.State.WorkProgress>(), CancellationToken.None);
        using (var equal = await CompareAsync(new(source, item), new(scope.Session, copy)))
        {
            await Assert.That(Text(equal)).IsEqualTo("4 and 4 rows: 0 added, 0 removed, 0 changed");
        }

        var table = scope.Dialect.Relation(copy);
        _ = await scope.Session.ExecuteAsync(
            $"DELETE FROM {table} WHERE id = 1; UPDATE {table} SET price = 2.25, name = NULL WHERE id = 2; INSERT INTO {table} (id, name) VALUES (9, 'nine')",
            CancellationToken.None);
        using (var different = await CompareAsync(new(source, item), new(scope.Session, copy)))
        {
            await Assert.That(Text(different)).IsEqualTo("4 and 4 rows: 1 added, 1 removed, 1 changed");
            var rows = new DifferenceRows(different, DifferenceKinds.All, false);
            await Assert.That(await SessionReader.TextAsync(((IRowSource)rows).ScanAsync(0, rows.Count, CancellationToken.None)))
                .IsEqualTo("Only left|1|one|1.50|2026-01-31;Changed|2|two → null|2.00 → 2.25|NULL;Only right|9|nine|NULL|NULL");
            await Assert.That(rows.Find(1)!.Changed!).IsEquivalentTo([false, false, true, true, false]);
            var wide = new DifferenceRows(different, DifferenceKinds.Changed, true);
            await Assert.That(string.Join('|', wide.Columns.Current)).IsEqualTo("Difference|id|name (left)|name (right)|price (left)|price (right)|changed (left)|changed (right)");
            await Assert.That(await SessionReader.TextAsync(((IRowSource)wide).ScanAsync(0, wide.Count, CancellationToken.None))).IsEqualTo("Changed|2|two|NULL|2.00|2.25|NULL|NULL");
            await ApplyAsync(different, new(different, DifferenceKinds.Right, false), true);
        }

        await Assert.That(await SessionReader.TextAsync(scope.Session, $"SELECT count(*) FROM {table}")).IsEqualTo("3");
        using (var rest = await CompareAsync(new(source, item), new(scope.Session, copy)))
        {
            await ApplyAsync(rest, new(rest, DifferenceKinds.All, false), false);
        }

        await Assert.That(await SessionReader.TextAsync(source, All)).IsEqualTo("2|NULL|2.25|NULL;3|three|3.00|NULL;4|four|4.00|NULL");
        _ = await source.Undo.UndoAsync(source.Undo.Entries.Value[0], CancellationToken.None);
        await Assert.That(await SessionReader.TextAsync(source, All)).IsEqualTo("1|one|1.50|2026-01-31;2|two|2.00|NULL;3|three|3.00|NULL;4|four|4.00|NULL");
    }

    /// <summary>Compares a pinned version with the current rows, and a query with a table.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    public async Task VersionsAndQueriesAreCompared()
    {
        await using var source = SourceFactory.CreateMemory(1);
        _ = await source.ExecuteAsync(Before, CancellationToken.None);
        var item = new CatalogItem(CatalogKind.Table, Stock);
        var pin = source.Pins.Add("before the change", source.Snapshot);
        _ = await source.ExecuteAsync("UPDATE stock SET price = 7 WHERE id > 2", CancellationToken.None);
        using (var versions = await CompareAsync(new(source, item) { Pin = pin }, new(source, item)))
        {
            await Assert.That(Text(versions)).IsEqualTo("4 and 4 rows: 0 added, 0 removed, 2 changed");
            await Assert.That(versions.Plan.Left.Refusal).IsNotNull();
            await Assert.That(versions.Plan.Right.Refusal).IsNull();
        }

        var query = CompareInput.From(new("results", source, null, "SELECT id, price AS price FROM stock WHERE id <> 1; ", null));
        using var queries = await CompareAsync(query, new(source, item) { Pin = pin });
        await Assert.That(string.Join(',', queries.Plan.Key)).IsEqualTo("id");
        await Assert.That(Text(queries)).IsEqualTo("3 and 4 rows: 1 added, 0 removed, 2 changed");
        var plan = queries.Plan with { Columns = ["id"] };
        using var fewer = new DifferenceStore(plan);
        await fewer.FillAsync(new Progress<CompareCounts>(), CancellationToken.None);
        await Assert.That(fewer.Counts.Changed).IsEqualTo(0);
    }

    /// <summary>Compares two sides with the suggested key and columns.</summary>
    /// <param name="left">First side.</param>
    /// <param name="right">Second side.</param>
    /// <returns>Differences.</returns>
    private static async Task<DifferenceStore> CompareAsync(CompareInput left, CompareInput right)
    {
        var plan = ComparePlan.Suggest(await CompareTable.OpenAsync(left, CancellationToken.None), await CompareTable.OpenAsync(right, CancellationToken.None));
        var store = new DifferenceStore(plan);
        await store.FillAsync(new Progress<CompareCounts>(), CancellationToken.None);
        return store;
    }

    /// <summary>Describes the numbers of a comparison.</summary>
    /// <param name="store">Differences.</param>
    /// <returns>Text.</returns>
    private static string Text(DifferenceStore store) =>
        $"{store.Counts.Left} and {store.Counts.Right} rows: {store.Counts.Added} added, {store.Counts.Removed} removed, {store.Counts.Changed} changed";

    /// <summary>Changes one side.</summary>
    /// <param name="store">All differences.</param>
    /// <param name="rows">Differences to remove.</param>
    /// <param name="changesRight">Whether the second side changes.</param>
    /// <returns>Completion of the change.</returns>
    private static async Task ApplyAsync(DifferenceStore store, DifferenceRows rows, bool changesRight)
    {
        var side = store.Plan.SideOf(changesRight);
        var converter = new DifferenceChanges(store.Comparer, side.Side.Table, changesRight);
        var changes = (await rows.ReadAsync(0, rows.Count, CancellationToken.None)).ConvertAll(converter.Convert);
        var outcome = await side.Input.Session.Editor!.ApplyAsync(side.Side.Table, changes, CancellationToken.None);
        await Assert.That(outcome.Applied).IsEqualTo(changes.Count);
    }
}
