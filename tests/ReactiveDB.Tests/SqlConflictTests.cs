// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exercises SQL insert conflict actions.</summary>
public sealed class SqlConflictTests
{
    /// <summary>Second row key.</summary>
    private const int Two = 2;

    /// <summary>Third row key.</summary>
    private const int Three = 3;

    /// <summary>Writable rows used by the conflict tests.</summary>
    private static readonly TableDefinition<int, (int Id, string Left, string Right)> Items =
        new TableDefinition<int, (int Id, string Left, string Right)>("items", static row => row.Id)
            .WithKeyColumn("id", static row => row.Id)
            .WithColumn("left_value", static row => row.Left)
            .WithColumn("right_value", static row => row.Right)
            .WithRowFactory(static values => ((int)values["id"]!, (string)values["left_value"]!, (string)values["right_value"]!));

    /// <summary>Ignores existing and repeated input keys while inserting new rows.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task DoNothingIgnoresConflicts()
    {
        var database = await CreateAsync();
        _ = await database.ExecuteSqlAsync("INSERT INTO items VALUES (1, 'old', 'row')", CancellationToken.None);
        var affected = await database.ExecuteSqlAsync("INSERT INTO items VALUES (1, 'ignored', 'old'), (2, 'first', 'new'), (2, 'second', 'new') ON CONFLICT DO NOTHING", CancellationToken.None);
        var rows = database.Current.Open(Items).Current.Rows;
        await Assert.That(affected).IsEqualTo(1L);
        await Assert.That(rows.Count).IsEqualTo(Two);
        await Assert.That(rows[1]).IsEqualTo((1, "old", "row"));
        await Assert.That(rows[Two]).IsEqualTo((Two, "first", "new"));
    }

    /// <summary>Updates a conflict using excluded and original values while inserting a new row.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task DoUpdateUsesExcludedAndOldValues()
    {
        var database = await CreateAsync();
        _ = await database.ExecuteSqlAsync("INSERT INTO items VALUES (1, 'old', 'tail')", CancellationToken.None);
        var affected = await database.ExecuteSqlAsync(
            "INSERT INTO items VALUES (1, 'new', 'incoming'), (2, 'fresh', 'row') "
            + "ON CONFLICT DO UPDATE SET left_value = excluded.left_value, right_value = items.left_value || ':' || excluded.right_value",
            CancellationToken.None);
        var rows = database.Current.Open(Items).Current.Rows;
        await Assert.That(affected).IsEqualTo((long)Two);
        await Assert.That(rows[1]).IsEqualTo((1, "new", "old:incoming"));
        await Assert.That(rows[Two]).IsEqualTo((Two, "fresh", "row"));
    }

    /// <summary>Evaluates multiple assignments against the same pre-update row.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task DoUpdateAssignmentsAreSimultaneous()
    {
        var database = await CreateAsync();
        _ = await database.ExecuteSqlAsync("INSERT INTO items VALUES (1, 'left', 'right')", CancellationToken.None);
        var affected = await database.ExecuteSqlAsync(
            "INSERT INTO items VALUES (1, 'unused', 'unused') "
            + "ON CONFLICT DO UPDATE SET left_value = items.right_value, right_value = items.left_value",
            CancellationToken.None);
        await Assert.That(affected).IsEqualTo(1L);
        await Assert.That(database.Current.Open(Items).Current.Rows[1]).IsEqualTo((1, "right", "left"));
    }

    /// <summary>Filters conflicting rows using existing and proposed values.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task DoUpdateWhereFiltersConflicts()
    {
        var database = await CreateAsync();
        _ = await database.ExecuteSqlAsync("INSERT INTO items VALUES (1, 'yes', 'old'), (2, 'no', 'old')", CancellationToken.None);
        var affected = await database.ExecuteSqlAsync(
            "INSERT INTO items VALUES (1, 'yes', 'updated'), (2, 'yes', 'ignored'), (3, 'new', 'row') "
            + "ON CONFLICT DO UPDATE SET right_value = excluded.right_value WHERE items.left_value = excluded.left_value",
            CancellationToken.None);
        var rows = database.Current.Open(Items).Current.Rows;
        await Assert.That(affected).IsEqualTo((long)Two);
        await Assert.That(rows[1]).IsEqualTo((1, "yes", "updated"));
        await Assert.That(rows[Two]).IsEqualTo((Two, "no", "old"));
        await Assert.That(rows[Three]).IsEqualTo((Three, "new", "row"));
    }

    /// <summary>Rolls back earlier inserts when a conflict update creates a duplicate key.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task FailedUpdateRollsBackStatement()
    {
        var database = await CreateAsync();
        _ = await database.ExecuteSqlAsync("INSERT INTO items VALUES (1, 'one', 'old'), (2, 'two', 'old')", CancellationToken.None);
        var before = database.Current;
        await Assert.That(async () => await database.ExecuteSqlAsync(
            "INSERT INTO items VALUES (3, 'new', 'row'), (1, 'conflict', 'row') "
            + "ON CONFLICT DO UPDATE SET id = 2",
            CancellationToken.None)).Throws<InvalidOperationException>();
        await Assert.That(database.Current).IsSameReferenceAs(before);
        var rows = database.Current.Open(Items).Current.Rows;
        await Assert.That(rows.Count).IsEqualTo(Two);
        await Assert.That(rows[1]).IsEqualTo((1, "one", "old"));
        await Assert.That(rows[Two]).IsEqualTo((Two, "two", "old"));
        await Assert.That(rows.ContainsKey(Three)).IsFalse();
    }

    /// <summary>Matches an explicit target case-insensitively and updates each stored key only once.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task TargetedInsertSelect()
    {
        var database = await CreateAsync();
        _ = await database.ExecuteSqlAsync("INSERT INTO items VALUES (1, 'old', 'row')", CancellationToken.None);
        var affected = await database.ExecuteSqlAsync(
            "INSERT INTO items SELECT 1 AS id, ' ON CONFLICT DO NOTHING' AS left_value, 'row' AS right_value FROM range(3) "
            + "ON CONFLICT (ID) DO UPDATE SET left_value = left_value || excluded.left_value;", CancellationToken.None);
        await Assert.That(affected).IsEqualTo(1L);
        await Assert.That(database.Current.Open(Items).Current.Rows[1].Left).IsEqualTo("old ON CONFLICT DO NOTHING");
    }

    /// <summary>Checks targets and assignments even on a table with no rows.</summary>
    /// <param name="sql">Invalid conflict statement.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments("INSERT OR IGNORE INTO items VALUES (1, 'a', 'b') ON CONFLICT DO NOTHING")]
    [Arguments("INSERT OR REPLACE INTO items VALUES (1, 'a', 'b') ON CONFLICT DO UPDATE SET id = 1")]
    [Arguments("INSERT INTO items VALUES (1, 'a', 'b') ON CONFLICT (left_value) DO NOTHING")]
    [Arguments("INSERT INTO items VALUES (1, 'a', 'b') ON CONFLICT (id, id) DO NOTHING")]
    [Arguments("INSERT INTO items VALUES (1, 'a', 'b') ON CONFLICT DO UPDATE SET bad = 2")]
    public async Task InvalidConflict(string sql)
    {
        var database = await CreateAsync();
        var before = database.Current;
        await Assert.That(async () => await database.ExecuteSqlAsync(sql, CancellationToken.None)).Throws<FormatException>();
        await Assert.That(database.Current).IsSameReferenceAs(before);
    }

    /// <summary>Resolves all primary key components independent of target order.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task CompositeTarget()
    {
        var database = new Database();
        var pairs = new TableDefinition<(int, int), (int A, int B, int Value)>("pairs", static row => (row.A, row.B))
            .WithKeyColumn("a", static row => row.A)
            .WithRowFactory(static values => ((int)values["a"]!, (int)values["b"]!, (int)values["v"]!))
            .WithKeyColumn("b", static row => row.B)
            .WithColumn("v", static row => row.Value);
        _ = await database.WriteAsync(
            async (tx, token) =>
            {
                _ = await tx.Create(pairs).InsertAsync([(1, Two, 1)], token);
                var count = await tx.ExecuteSqlAsync("INSERT INTO pairs VALUES (1,2,2), (2,1,1) ON CONFLICT (b,A) DO UPDATE SET v = v + excluded.v", token);
                await Assert.That(count).IsEqualTo((long)Two);
            },
            CancellationToken.None);

        var rows = database.Current.Open(pairs).Current.Rows;
        await Assert.That(rows[(1, Two)].Value).IsEqualTo(Three);
        await Assert.That(rows[(Two, 1)].Value).IsEqualTo(1);
        await Assert.That(async () => await database.ExecuteSqlAsync("INSERT INTO pairs VALUES (1,2,3) ON CONFLICT (a) DO NOTHING", CancellationToken.None)).Throws<FormatException>();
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
