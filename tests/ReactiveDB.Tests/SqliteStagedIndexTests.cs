// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks index ownership when staging imported SQLite tables.</summary>
public sealed class SqliteStagedIndexTests
{
    /// <summary>Index name shared by collision cases.</summary>
    private const string IndexName = "shared_index";

    /// <summary>Case variant of the shared index name.</summary>
    private const string UpperIndexName = "SHARED_INDEX";

    /// <summary>First staged table name.</summary>
    private const string FirstTable = "first";

    /// <summary>Rejected staged table name.</summary>
    private const string SecondTable = "second";

    /// <summary>Later independent staged table name.</summary>
    private const string ThirdTable = "third";

    /// <summary>A collision with an existing unique or nonunique index rolls back earlier staged tables.</summary>
    /// <param name="existingUnique">Whether the committed index is unique.</param>
    /// <param name="importedUnique">Whether the imported index is unique.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false, false)]
    [Arguments(false, true)]
    [Arguments(true, false)]
    [Arguments(true, true)]
    public async Task ExistingIndexRollsBack(bool existingUnique, bool importedUnique)
    {
        var database = new Database();
        var token = CancellationToken.None;
        _ = await database.ExecuteSqlAsync("CREATE TABLE present (id INTEGER PRIMARY KEY)", token);
        _ = await database.ExecuteSqlAsync($"CREATE {(existingUnique ? "UNIQUE " : string.Empty)}INDEX {IndexName} ON present (id)", token);
        _ = await database.ExecuteSqlAsync("INSERT INTO present VALUES (1)", token);
        var before = database.Current;
        var imported = Indexed(UpperIndexName, importedUnique);
        await Assert.That(async () => await database.WriteAsync(
            (transaction, _) =>
            {
                transaction.StageSqliteTable(FirstTable, new("id INTEGER PRIMARY KEY"));
                transaction.StageSqliteTable(SecondTable, imported);
                return ValueTask.CompletedTask;
            },
            token)).Throws<InvalidOperationException>();
        await Assert.That(database.Current).IsSameReferenceAs(before);
        await Assert.That(database.Current.Names).DoesNotContain(FirstTable);
        await Assert.That(database.Current.Names).DoesNotContain(SecondTable);
        var row = await database.Current.QuerySql("SELECT id FROM present", token).SingleAsync();
        await Assert.That(row["id"]).IsEqualTo(1);
    }

    /// <summary>Two staged tables cannot claim the same index regardless of index kind or case.</summary>
    /// <param name="firstUnique">Whether the first index is unique.</param>
    /// <param name="secondUnique">Whether the second index is unique.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false, false)]
    [Arguments(false, true)]
    [Arguments(true, false)]
    [Arguments(true, true)]
    public async Task EarlierStagedIndexRollsBack(bool firstUnique, bool secondUnique)
    {
        var database = new Database();
        var before = database.Current;
        var first = Indexed(IndexName, firstUnique);
        var second = Indexed(UpperIndexName, secondUnique);
        await Assert.That(async () => await database.WriteAsync(
            (transaction, _) =>
            {
                transaction.StageSqliteTable(FirstTable, first);
                transaction.StageSqliteTable(SecondTable, second);
                return ValueTask.CompletedTask;
            },
            CancellationToken.None)).Throws<InvalidOperationException>();
        await Assert.That(database.Current).IsSameReferenceAs(before);
        await Assert.That(database.Current.Names).DoesNotContain(FirstTable);
        await Assert.That(database.Current.Names).DoesNotContain(SecondTable);
    }

    /// <summary>A caught collision leaves the transaction usable and does not stage the rejected table.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CaughtCollisionDoesNotStageRejectedTable()
    {
        var database = new Database();
        _ = await database.WriteAsync(
            async (transaction, _) =>
            {
                transaction.StageSqliteTable(FirstTable, Indexed(IndexName, false));
                await Assert.That(() => transaction.StageSqliteTable(SecondTable, Indexed(UpperIndexName, true))).Throws<InvalidOperationException>();
                transaction.StageSqliteTable(ThirdTable, Indexed("other_index", true));
            },
            CancellationToken.None);
        await Assert.That(database.Current.Names).Contains(FirstTable);
        await Assert.That(database.Current.Names).DoesNotContain(SecondTable);
        await Assert.That(database.Current.Names).Contains(ThirdTable);
    }

    /// <summary>Rejects duplicate standalone names within one detached table.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DuplicateNamesWithinImportedTable()
    {
        var database = new Database();
        var before = database.Current;
        var table = Indexed(IndexName, true);
        table.AddIndex(UpperIndexName, ["code"], false, CancellationToken.None);
        await Assert.That(async () => await database.WriteAsync(
            (transaction, _) =>
            {
                transaction.StageSqliteTable(FirstTable, table);
                return ValueTask.CompletedTask;
            },
            CancellationToken.None)).Throws<InvalidOperationException>();
        await Assert.That(database.Current).IsSameReferenceAs(before);
        await Assert.That(database.Current.Names).DoesNotContain(FirstTable);
    }

    /// <summary>Creates a detached table with a standalone index and an implicit unique constraint.</summary>
    /// <param name="name">Standalone index name.</param>
    /// <param name="unique">Whether the standalone index is unique.</param>
    /// <returns>Detached indexed table.</returns>
    private static SqlTable Indexed(string name, bool unique)
    {
        var table = new SqlTable("id INTEGER PRIMARY KEY, code INTEGER UNIQUE");
        table.AddIndex(name, ["id"], unique, CancellationToken.None);
        return table;
    }
}
