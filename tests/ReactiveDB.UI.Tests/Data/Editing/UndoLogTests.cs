// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Editing;
using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.Tests.Data.Editing;

/// <summary>Checks that changes of a ReactiveDB database can be undone.</summary>
public sealed class UndoLogTests
{
    /// <summary>Key column.</summary>
    private const string Id = "id";

    /// <summary>Description of a change.</summary>
    private const string Edit = "Edit items";

    /// <summary>Creates a table whose rows can refer to each other, and a table that refers to it.</summary>
    private const string TablesSql = "CREATE TABLE items (id INTEGER PRIMARY KEY, code VARCHAR UNIQUE, parent INTEGER REFERENCES items (id), tags INTEGER[]);"
        + "CREATE TABLE parts (id INTEGER PRIMARY KEY, item INTEGER REFERENCES items (id));"
        + "INSERT INTO items VALUES (1, 'a', 2, [1]), (2, 'b', NULL, NULL), (3, 'c', 1, [3, 3]); INSERT INTO parts VALUES (10, 1), (11, 3), (12, NULL)";

    /// <summary>Reads the first table.</summary>
    private const string ItemsQuery = "SELECT * FROM items ORDER BY id";

    /// <summary>Reads the second table.</summary>
    private const string PartsQuery = "SELECT * FROM parts ORDER BY id";

    /// <summary>First state of the first table.</summary>
    private const string FirstItems = "1|a|2|[1];2|b|NULL|NULL;3|c|1|[3, 3]";

    /// <summary>First state of the second table.</summary>
    private const string FirstParts = "10|1;11|3;12|NULL";

    /// <summary>First table.</summary>
    private static readonly TableModel Items = Create("items", "id INTEGER!;code VARCHAR;parent INTEGER;tags INTEGER[]", "parent") with { Keys = [new(null, true, [Id]), new(null, false, ["code"])] };

    /// <summary>Second table.</summary>
    private static readonly TableModel Parts = Create("parts", "id INTEGER!;item INTEGER", "item");

    /// <summary>Changes of several tables are undone together, and the undo can be undone.</summary>
    /// <param name="onDisk">Whether the database is a file.</param>
    /// <returns>Completion of the test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task ChangesAreUndoneAndRepeated(bool onDisk)
    {
        await using var source = await NativeSource.OpenAsync(onDisk, TablesSql);
        using var log = Create(source, TimeProvider.System);
        _ = await RunAsync(
            log,
            "UPDATE parts SET item = NULL",
            "DELETE FROM items WHERE id = 3",
            "DELETE FROM items WHERE id = 1",
            "INSERT INTO items VALUES (4, 'a', 2, [4])",
            "UPDATE items SET code = 'c', tags = [2] WHERE id = 2",
            "INSERT INTO parts VALUES (13, 4)",
            "UPDATE parts SET item = 4 WHERE id = 10");
        var changed = (await source.TextAsync(ItemsQuery), await source.TextAsync(PartsQuery));
        await Assert.That(changed).IsEqualTo(("2|c|NULL|[2];4|a|2|[4]", "10|4;11|NULL;12|NULL;13|4"));
        await Assert.That(log.Entries.Value[0].Title).IsEqualTo("Undo: Edit items");
        var outcome = await log.UndoAsync(log.Entries.Value[0], CancellationToken.None);
        await Assert.That(Text(outcome)).IsEqualTo("7 restored");
        await Assert.That(await source.TextAsync(ItemsQuery)).IsEqualTo(FirstItems);
        await Assert.That(await source.TextAsync(PartsQuery)).IsEqualTo(FirstParts);
        await Assert.That(log.Entries.Value.Count).IsEqualTo(1);
        await Assert.That(log.Entries.Value[0].Title).IsEqualTo("Repeat: Edit items");
        _ = await log.UndoAsync(log.Entries.Value[0], CancellationToken.None);
        await Assert.That((await source.TextAsync(ItemsQuery), await source.TextAsync(PartsQuery))).IsEqualTo(changed);
        await Assert.That(log.Entries.Value[0].Title).IsEqualTo("Undo: Edit items");
    }

    /// <summary>Later changes of other rows stay, and later changes of the same rows are reported without storing anything.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    public async Task LaterChangesAreKept()
    {
        await using var source = await NativeSource.OpenAsync(false, TablesSql);
        using var log = Create(source, TimeProvider.System);
        _ = await RunAsync(log, "UPDATE parts SET item = 2", "DELETE FROM parts WHERE id = 12", "INSERT INTO parts VALUES (13, 2)");
        var entry = log.Entries.Value[0];
        _ = await source.ExecuteAsync("UPDATE items SET code = 'later' WHERE id = 3");
        _ = await source.ExecuteAsync("UPDATE parts SET item = 3 WHERE id IN (11, 13)");
        _ = await source.ExecuteAsync("INSERT INTO parts VALUES (12, 1)");
        await Assert.That(Text(await log.UndoAsync(entry, CancellationToken.None))).IsEqualTo("0 restored, parts Delete now 13|3, parts Insert now 12|1");
        await Assert.That(await source.TextAsync(PartsQuery)).IsEqualTo("10|2;11|3;12|1;13|3");
        _ = await source.ExecuteAsync("DELETE FROM parts WHERE id IN (12, 13)");
        await Assert.That(Text(await log.UndoAsync(entry, CancellationToken.None))).IsEqualTo("2 restored");
        await Assert.That(await source.TextAsync(PartsQuery)).IsEqualTo(FirstParts);
        await Assert.That(await source.TextAsync("SELECT code FROM items WHERE id = 3")).IsEqualTo("later");
    }

    /// <summary>A constraint that no longer allows the earlier rows stops the undo and names the reason.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    public async Task ConstraintsStopAnUndo()
    {
        await using var source = await NativeSource.OpenAsync(false, TablesSql);
        using var log = Create(source, TimeProvider.System);
        _ = await RunAsync(log, "DELETE FROM parts WHERE id = 10");
        _ = await source.ExecuteAsync("UPDATE items SET parent = NULL");
        _ = await source.ExecuteAsync("DELETE FROM items WHERE id = 1");
        var error = await Assert.That(async () => _ = await log.UndoAsync(log.Entries.Value[0], CancellationToken.None)).Throws<RowChangeException>();
        await Assert.That(error!.Column).IsEqualTo("item");
        await Assert.That(await source.TextAsync(PartsQuery)).IsEqualTo("11|3;12|NULL");
        await Assert.That(log.Entries.Value.Count).IsEqualTo(1);
    }

    /// <summary>Only a few states are kept, and only for some time.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    public async Task OldStatesAreReleased()
    {
        const int Hour = 60;
        const int Minutes = 20;
        await using var source = await NativeSource.OpenAsync(false, TablesSql);
        var time = new ManualTime();
        using var log = Create(source, time);
        for (var index = 0; index <= UndoLog.MaximumEntries; index++)
        {
            _ = await RunAsync(log, $"UPDATE parts SET id = id + {Minutes} WHERE id = (SELECT MIN(id) FROM parts)");
        }

        await Assert.That(log.Entries.Value.Count).IsEqualTo(UndoLog.MaximumEntries);
        time.Advance(Minutes);
        _ = await RunAsync(log, "DELETE FROM parts");
        var old = log.Entries.Value[^1];
        time.Advance(Minutes);
        await Assert.That(log.Entries.Value.Count).IsEqualTo(1);
        var error = await Assert.That(async () => _ = await log.UndoAsync(old, CancellationToken.None)).Throws<InvalidOperationException>();
        await Assert.That(error!.Message).IsEqualTo("This change is too old to undo.");
        time.Advance(Hour);
        await Assert.That(log.Entries.Value).IsEmpty();
    }

    /// <summary>The log tells when a change cannot be undone, and forgets writes that changed nothing.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    public async Task ImpossibleUndoIsExplained()
    {
        await using var source = await NativeSource.OpenAsync(false, $"{TablesSql}; CREATE TABLE notes (note VARCHAR)");
        using var log = Create(source, TimeProvider.System);
        await log.TrackAsync(Edit, [Items], static _ => ValueTask.CompletedTask, CancellationToken.None);
        await Assert.That(log.Entries.Value).IsEmpty();
        await log.TrackAsync(Edit, [TestTable.Create("notes", "note VARCHAR", string.Empty)], async _ => await source.ExecuteAsync("INSERT INTO notes VALUES ('x')"), CancellationToken.None);
        await Assert.That(log.Entries.Value[0].Refusal).IsEqualTo("notes has no primary key, so its earlier rows cannot be found again.");
        await Assert.That(log.Entries.Value[0].Before).IsNull();
        await log.TrackAsync(Edit, [Parts], async _ => await source.ExecuteAsync("DELETE FROM parts WHERE id = 10"), CancellationToken.None);
        _ = await source.ExecuteAsync("ALTER TABLE parts ADD COLUMN extra INTEGER");
        var error = await Assert.That(async () => _ = await log.UndoAsync(log.Entries.Value[0], CancellationToken.None)).Throws<InvalidOperationException>();
        await Assert.That(error!.Message).IsEqualTo("The columns of a table were changed since then, so its earlier rows no longer fit.");
    }

    /// <summary>Another writer that commits at the same moment makes a change impossible to tell apart.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    public async Task OverlappingWritesCannotBeUndone()
    {
        await using var source = await NativeSource.OpenAsync(false, TablesSql);
        using var log = new UndoLog(() => source.Current, WriteTwiceAsync, SqlDialects.Native, TimeProvider.System);
        _ = await RunAsync(log, "DELETE FROM parts WHERE id = 11");
        await Assert.That(log.Entries.Value[0].Refusal).StartsWith("Something else changed the database");

        async ValueTask<long> WriteTwiceAsync(Func<DatabaseTransaction, CancellationToken, ValueTask> action, CancellationToken cancellationToken)
        {
            var version = await source.WriteAsync(action, cancellationToken);
            _ = await source.ExecuteAsync("DELETE FROM parts WHERE id = 12");
            return version;
        }
    }

    /// <summary>A long operation cannot be undone when somebody saved changes of the same table meanwhile, because these would be lost with it.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    public async Task ChangesSavedDuringAnOperationAreKept()
    {
        await using var source = await NativeSource.OpenAsync(false, TablesSql);
        using var log = Create(source, TimeProvider.System);
        await log.TrackAsync(
            "Import",
            [Parts],
            async stop =>
            {
                _ = await source.ExecuteAsync("INSERT INTO parts VALUES (20, 1)");
                stop.ThrowIfCancellationRequested();
                _ = await RunAsync(log, "UPDATE parts SET item = 2 WHERE id = 10");
            },
            CancellationToken.None);
        await Assert.That(log.Entries.Value[0].Refusal).StartsWith("Something else changed the database");
        await Assert.That(log.Entries.Value[1].Refusal).IsNull();
        await log.TrackAsync(
            "Import",
            [Parts],
            async stop =>
            {
                _ = await source.ExecuteAsync("INSERT INTO parts VALUES (21, 1)");
                _ = await log.WriteAsync("Edit", [Items], static async (transaction, token) => _ = await transaction.ExecuteSqlAsync("UPDATE items SET code = 'd' WHERE id = 3", token), stop);
            },
            CancellationToken.None);
        await Assert.That(log.Entries.Value[0].Refusal).IsNull();
    }

    /// <summary>The editor of a session saves through the log, so that saved edits can be undone.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    public async Task SavedEditsAreUndone()
    {
        await using var source = await NativeSource.OpenAsync(false, TablesSql);
        using var log = Create(source, TimeProvider.System);
        var editor = new NativeRowEditor(log, SqlDialects.Native);
        _ = await editor.ApplyAsync(Parts, [Change.Update(SessionReader.Row("10|1"), "id=20;item=2")], CancellationToken.None);
        await Assert.That(log.Entries.Value[0].Description).IsEqualTo("Change 1 row of parts");
        await Assert.That(await source.TextAsync(PartsQuery)).IsEqualTo("11|3;12|NULL;20|2");
        await Assert.That(Text(await log.UndoAsync(log.Entries.Value[0], CancellationToken.None))).IsEqualTo("2 restored");
        await Assert.That(await source.TextAsync(PartsQuery)).IsEqualTo(FirstParts);
        _ = await editor.ApplyAsync(Parts, [Change.Insert("id=21"), Change.Insert("id=22")], CancellationToken.None);
        await Assert.That(log.Entries.Value[0].Description).IsEqualTo("Add 2 rows to parts");
        _ = await editor.ApplyAsync(Parts, [Change.Delete(SessionReader.Row("21|NULL"))], CancellationToken.None);
        await Assert.That(log.Entries.Value[0].Description).IsEqualTo("Delete 1 row from parts");
    }

    /// <summary>A change of many rows that refer to rows stored later is undone within a reasonable time.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    public async Task LargeChangesAreUndone()
    {
        const int Count = 20_000;
        const int Kept = 10_000;
        await using var source = await NativeSource.OpenAsync(
            true,
            "CREATE TABLE items (id INTEGER PRIMARY KEY, code VARCHAR UNIQUE, parent INTEGER REFERENCES items (id), tags INTEGER[]);"
            + $"INSERT INTO items (id, code, parent) SELECT i, 'c' || i, {Count} FROM generate_series(1, {Count}) AS t(i); CREATE TABLE parts (id INTEGER PRIMARY KEY, item INTEGER)");
        using var log = Create(source, TimeProvider.System);
        _ = await RunAsync(log, "UPDATE items SET parent = NULL", $"DELETE FROM items WHERE id > {Kept}", "UPDATE items SET code = 'x' || id");
        await Assert.That(Text(await log.UndoAsync(log.Entries.Value[0], CancellationToken.None))).IsEqualTo($"{Count} restored");
        await Assert.That(await source.TextAsync("SELECT COUNT(*) AS a, COUNT(DISTINCT code) AS b, MIN(parent) AS c, COUNT(parent) AS d FROM items WHERE code LIKE 'c%'"))
            .IsEqualTo($"{Count}|{Count}|{Count}|{Count}");
    }

    /// <summary>Creates a log for a database.</summary>
    /// <param name="source">Database.</param>
    /// <param name="time">Clock.</param>
    /// <returns>The log.</returns>
    private static UndoLog Create(NativeSource source, TimeProvider time) => new(() => source.Current, source.WriteAsync, SqlDialects.Native, time);

    /// <summary>Describes a table that refers to the first one.</summary>
    /// <param name="name">Table.</param>
    /// <param name="columns">Columns.</param>
    /// <param name="reference">Column with the reference.</param>
    /// <returns>The model.</returns>
    private static TableModel Create(string name, string columns, string reference) =>
        TestTable.Create(name, columns, Id, "main") with { ForeignKeys = [new(null, [reference], new(CatalogKind.Table, "items", "main"), [Id])] };

    /// <summary>Runs statements in one remembered transaction.</summary>
    /// <param name="log">Log.</param>
    /// <param name="statements">Statements.</param>
    /// <returns>The committed version.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static ValueTask<long> RunAsync(UndoLog log, params string[] statements) => log.WriteAsync(
        Edit,
        [Parts, Items],
        async (transaction, token) =>
        {
            foreach (var statement in statements)
            {
                _ = await transaction.ExecuteSqlAsync(statement, token);
            }
        },
        CancellationToken.None);

    /// <summary>Describes an outcome.</summary>
    /// <param name="outcome">Outcome.</param>
    /// <returns>The number of rows and the conflicts.</returns>
    private static string Text(UndoOutcome outcome)
    {
        return $"{outcome.Restored} restored{TestRows.Generate(outcome.Conflicts.Count, string.Empty, index => Describe(outcome.Conflicts[index]))}";

        static string Describe(UndoConflict conflict) => $", {conflict.Table.Item.Name} {conflict.Change.Kind} now {TestRows.Text(conflict.Current)}";
    }
}
