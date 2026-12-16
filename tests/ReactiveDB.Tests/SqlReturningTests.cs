// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveUI.Primitives;

namespace ReactiveDB.Tests;

/// <summary>Exercises result rows from SQL mutations.</summary>
public sealed class SqlReturningTests
{
    /// <summary>The second key and expected two-row count.</summary>
    private const int Two = 2;

    /// <summary>The third key and expected column count.</summary>
    private const int Three = 3;

    /// <summary>First text column.</summary>
    private const string LeftColumn = "left_value";

    /// <summary>Second text column.</summary>
    private const string RightColumn = "right_value";

    /// <summary>The table used by the tests.</summary>
    private static readonly TableDefinition<int, (int Id, string Left, string Right)> Items =
        new TableDefinition<int, (int Id, string Left, string Right)>("items", static row => row.Id)
            .WithKeyColumn("id", static row => row.Id)
            .WithColumn(LeftColumn, static row => row.Left)
            .WithColumn(RightColumn, static row => row.Right)
            .WithRowFactory(static values => ((int)values["id"]!, (string)values[LeftColumn]!, (string)values[RightColumn]!));

    /// <summary>Returns every stored column for an inserted row.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task InsertReturningStar()
    {
        var database = await CreateAsync();
        var rows = await database.ExecuteReturningAsync("INSERT INTO items VALUES (1, 'first', 'tail') RETURNING *", CancellationToken.None);
        await Assert.That(rows.Count).IsEqualTo(1);
        await Assert.That(rows[0].Count).IsEqualTo(Three);
        await Assert.That(rows[0]["id"]).IsEqualTo(1);
        await Assert.That(rows[0][LeftColumn]).IsEqualTo("first");
        await Assert.That(rows[0][RightColumn]).IsEqualTo("tail");
        await Assert.That(database.Current.Open(Items).Current.Rows[1]).IsEqualTo((1, "first", "tail"));
    }

    /// <summary>Evaluates expressions and aliases against the inserted row.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task InsertReturningExpressions()
    {
        var database = await CreateAsync();
        var rows = await database.ExecuteReturningAsync(
            "INSERT INTO items VALUES (1, 'first', 'tail') RETURNING id AS item_id, left_value || ':' || right_value AS combined",
            CancellationToken.None);
        await Assert.That(rows.Count).IsEqualTo(1);
        await Assert.That(rows[0].Count).IsEqualTo(Two);
        await Assert.That(rows[0]["item_id"]).IsEqualTo(1);
        await Assert.That(rows[0]["combined"]).IsEqualTo("first:tail");
    }

    /// <summary>Returns rows inserted from a query.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task InsertSelectReturning()
    {
        var database = await CreateAsync();
        var rows = await database.ExecuteReturningAsync(
            "INSERT INTO items SELECT 1 AS id, 'from' AS left_value, 'query' AS right_value FROM range(1) RETURNING *",
            CancellationToken.None);
        await Assert.That(rows.Count).IsEqualTo(1);
        await Assert.That(rows[0]["id"]).IsEqualTo(1);
        await Assert.That(rows[0][LeftColumn]).IsEqualTo("from");
        await Assert.That(rows[0][RightColumn]).IsEqualTo("query");
    }

    /// <summary>Returns the updated values independently of mutation order.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task UpdateReturningNewValues()
    {
        var database = await CreateAsync();
        _ = await database.ExecuteSqlAsync("INSERT INTO items VALUES (1, 'one', 'old'), (2, 'two', 'old')", CancellationToken.None);
        var rows = await database.ExecuteReturningAsync(
            "UPDATE items SET right_value = left_value || ':new' RETURNING id, right_value",
            CancellationToken.None);
        await Assert.That(rows.Count).IsEqualTo(Two);
        await Assert.That(FindRow(rows, 1)[RightColumn]).IsEqualTo("one:new");
        await Assert.That(FindRow(rows, Two)[RightColumn]).IsEqualTo("two:new");
    }

    /// <summary>Returns deleted values and no rows when no records match.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task DeleteReturningOldValuesAndEmptyResult()
    {
        var database = await CreateAsync();
        _ = await database.ExecuteSqlAsync("INSERT INTO items VALUES (1, 'old', 'value')", CancellationToken.None);
        var rows = await database.ExecuteReturningAsync("DELETE FROM items WHERE id = 1 RETURNING *", CancellationToken.None);
        await Assert.That(rows.Count).IsEqualTo(1);
        await Assert.That(rows[0]["id"]).IsEqualTo(1);
        await Assert.That(rows[0][LeftColumn]).IsEqualTo("old");
        await Assert.That(rows[0][RightColumn]).IsEqualTo("value");
        await Assert.That(database.Current.Open(Items).Current.Rows.Count).IsEqualTo(0);
        var empty = await database.ExecuteReturningAsync("DELETE FROM items WHERE id = 1 RETURNING *", CancellationToken.None);
        await Assert.That(empty.Count).IsEqualTo(0);
    }

    /// <summary>Returns updated and inserted rows while excluding a filtered conflict.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task ConflictUpdateWhereReturnsOnlyChangedRows()
    {
        var database = await CreateAsync();
        _ = await database.ExecuteSqlAsync("INSERT INTO items VALUES (1, 'yes', 'old'), (2, 'no', 'old')", CancellationToken.None);
        var rows = await database.ExecuteReturningAsync(
            "INSERT INTO items VALUES (1, 'yes', 'updated'), (2, 'yes', 'ignored'), (3, 'new', 'row') "
            + "ON CONFLICT DO UPDATE SET right_value = excluded.right_value WHERE items.left_value = excluded.left_value RETURNING *",
            CancellationToken.None);
        await Assert.That(rows.Count).IsEqualTo(Two);
        await Assert.That(FindRow(rows, 1)[RightColumn]).IsEqualTo("updated");
        await Assert.That(FindRow(rows, Three)[RightColumn]).IsEqualTo("row");
        await Assert.That(database.Current.Open(Items).Current.Rows[Two]).IsEqualTo((Two, "no", "old"));
    }

    /// <summary>Returns only newly inserted rows when conflicts are ignored.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task ConflictDoNothingReturnsOnlyInsertedRows()
    {
        var database = await CreateAsync();
        _ = await database.ExecuteSqlAsync("INSERT INTO items VALUES (1, 'old', 'row')", CancellationToken.None);
        var rows = await database.ExecuteReturningAsync(
            "INSERT INTO items VALUES (1, 'ignored', 'row'), (2, 'new', 'row') ON CONFLICT DO NOTHING RETURNING *",
            CancellationToken.None);
        await Assert.That(rows.Count).IsEqualTo(1);
        await Assert.That(rows[0]["id"]).IsEqualTo(Two);
        await Assert.That(rows[0][LeftColumn]).IsEqualTo("new");
        await Assert.That(database.Current.Open(Items).Current.Rows[1]).IsEqualTo((1, "old", "row"));
    }

    /// <summary>Each subscription executes one write and observes the committed results.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task ColdSignal()
    {
        var database = await CreateAsync();
        var before = database.Current;
        var signal = database.ExecuteReturningSignal("INSERT INTO items VALUES (1, 'a RETURNING b', 'value') ON CONFLICT DO NOTHING RETURNING items.*;");
        await Assert.That(database.Current).IsSameReferenceAs(before);
        var rows = await signal.CollectArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(rows[0][LeftColumn]).IsEqualTo("a RETURNING b");
        await Assert.That((await signal.CollectArrayAsync()).Length).IsEqualTo(0);
        var removed = await database.ExecuteReturningSignal("DELETE FROM items RETURNING items.id AS removed").CollectArrayAsync();
        await Assert.That(removed[0]["removed"]).IsEqualTo(1);
    }

    /// <summary>Invalid result shapes are rejected before the write.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task InvalidShape()
    {
        var database = await CreateAsync();
        var before = database.Current;
        await Assert.That(async () => await database.ExecuteReturningAsync("DROP TABLE items", CancellationToken.None)).Throws<FormatException>();
        await Assert.That(async () => await database.ExecuteSqlAsync("DELETE FROM items RETURNING *", CancellationToken.None)).Throws<FormatException>();
        await Assert.That(async () => await database.ExecuteReturningAsync("DELETE FROM items RETURNING missing", CancellationToken.None)).Throws<ArgumentException>();
        await Assert.That(async () => await database.ExecuteReturningAsync("DELETE FROM items RETURNING id, id", CancellationToken.None)).Throws<FormatException>();
        await Assert.That(database.Current).IsSameReferenceAs(before);
    }

    /// <summary>A projection failure after a valid row leaves even the transaction-local table unchanged.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task FailedProjectionIsAtomic()
    {
        var database = await CreateAsync();
        const string sql = "INSERT INTO items VALUES (1, '1', 'first'), (2, 'bad', 'second') RETURNING CAST(left_value AS INTEGER) AS number";
        _ = await database.WriteAsync(
            static async (tx, token) =>
            {
                await Assert.That(async () => await tx.ExecuteReturningAsync(sql, token)).Throws<FormatException>();
                await Assert.That(tx.Open(Items).Current.Rows.Count).IsEqualTo(0);
            },
            CancellationToken.None);
        var before = database.Current;
        await Assert.That(async () => await database.ExecuteReturningSignal(sql).CollectArrayAsync()).Throws<FormatException>();
        await Assert.That(database.Current).IsSameReferenceAs(before);
    }

    /// <summary>Returned columns share a schema and keep their own values across all dictionary APIs.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task ResultDictionary()
    {
        var database = await CreateAsync();
        var rows = await database.ExecuteReturningAsync(
            "INSERT INTO items VALUES (1, 'a', 'b'), (2, 'c', 'd') RETURNING items.id, left_value AS label, NULL AS missing",
            CancellationToken.None);
        var first = FindRow(rows, 1);
        await Assert.That(string.Join(",", first.Keys)).IsEqualTo("id,label,missing");
        await Assert.That(string.Join(",", first.Values)).IsEqualTo("1,a,");
        await Assert.That(first.ContainsKey("LABEL")).IsTrue();
        await Assert.That(first.TryGetValue("label", out var label)).IsTrue();
        await Assert.That(label).IsEqualTo("a");
        await Assert.That(first.TryGetValue("unknown", out var absent)).IsFalse();
        await Assert.That(absent).IsNull();
        await Assert.That(first.TryGetValue("missing", out var present)).IsTrue();
        await Assert.That(present).IsNull();
        await Assert.That(FindRow(rows, Two)["label"]).IsEqualTo("c");
        var count = 0;
        foreach (var pair in first)
        {
            await Assert.That(pair.Value).IsEqualTo(first[pair.Key]);
            count++;
        }

        await Assert.That(count).IsEqualTo(Three);
        var entries = new List<object>();
        foreach (var entry in (System.Collections.IEnumerable)first)
        {
            entries.Add(entry);
        }

        await Assert.That(entries.Count).IsEqualTo(Three);
    }

    /// <summary>A wildcard cannot silently delete data from a table without mapped columns.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task UnmappedWildcard()
    {
        var database = new Database();
        var raw = new TableDefinition<int, int>("raw", static id => id);
        _ = await database.WriteAsync(
            async (tx, token) =>
            {
                _ = await tx.Create(raw).InsertAsync([1], token);
            },
            CancellationToken.None);
        await Assert.That(async () => await database.ExecuteReturningAsync("DELETE FROM raw RETURNING *", CancellationToken.None)).Throws<InvalidOperationException>();
        await Assert.That(database.Current.Open(raw).Current.Rows.Count).IsEqualTo(1);
    }

    /// <summary>Finds a returned row without depending on its position.</summary>
    /// <param name="rows">Returned rows.</param>
    /// <param name="id">Expected key.</param>
    /// <returns>The matching row.</returns>
    /// <exception cref="InvalidOperationException">Missing result.</exception>
    private static IReadOnlyDictionary<string, object?> FindRow(IReadOnlyList<IReadOnlyDictionary<string, object?>> rows, int id)
    {
        foreach (var row in rows)
        {
            if (Equals(row["id"], id))
            {
                return row;
            }
        }

        throw new InvalidOperationException($"Expected returned row with id {id}.");
    }

    /// <summary>Creates an empty writable table.</summary>
    /// <returns>The initialized database.</returns>
    private static async Task<Database> CreateAsync()
    {
        var database = new Database();
        _ = await database.WriteAsync(
            static (transaction, token) =>
            {
                _ = transaction.Create(Items);
                return ValueTask.CompletedTask;
            },
            CancellationToken.None);
        return database;
    }
}
