// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks imported foreign keys and their mutation behavior.</summary>
public sealed class SqliteImportForeignTests
{
    /// <summary>Total fixture rows.</summary>
    private const long ImportedRows = 5;

    /// <summary>Number of child rows remaining after deleting referenced children.</summary>
    private const long RemainingChildren = 2;

    /// <summary>Imported references enforce child and parent writes while allowing null keys.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ForeignKeyMutationsAndMetadata()
    {
        await using var stream = SqliteRelationalFixture.Open();
        await using var source = await SqliteSnapshot.OpenAsync(stream, true, CancellationToken.None);
        var database = new Database();
        var imported = await SqliteMigration.ImportTablesAsync(database, source, [], 1, CancellationToken.None);
        await Assert.That(imported.Rows).IsEqualTo(ImportedRows);
        var reference = await database.Current.QuerySql(
            "SELECT table_name, referenced_table FROM reactivedb_constraints() WHERE constraint_type = 'FOREIGN KEY'",
            CancellationToken.None).SingleAsync();
        await Assert.That(reference["table_name"]).IsEqualTo("children");
        await Assert.That(reference["referenced_table"]).IsEqualTo("parents");
        var nullable = await database.Current.QuerySql("SELECT parent_id, note FROM children WHERE id = 3", CancellationToken.None).SingleAsync();
        await Assert.That(nullable["parent_id"]).IsNull();
        await Assert.That(nullable["note"]).IsNull();

        var before = database.Current;
        await Assert.That(async () => await database.ExecuteSqlAsync("INSERT INTO children VALUES (4, 99, 'bad')", CancellationToken.None))
            .Throws<InvalidOperationException>();
        await Assert.That(async () => await database.ExecuteSqlAsync("UPDATE children SET parent_id = 99 WHERE id = 3", CancellationToken.None))
            .Throws<InvalidOperationException>();
        await Assert.That(async () => await database.ExecuteSqlAsync("DELETE FROM parents WHERE id = 1", CancellationToken.None))
            .Throws<InvalidOperationException>();
        await Assert.That(async () => await database.ExecuteSqlAsync("UPDATE parents SET id = 99 WHERE id = 1", CancellationToken.None))
            .Throws<InvalidOperationException>();
        await Assert.That(database.Current).IsSameReferenceAs(before);

        _ = await database.ExecuteSqlAsync("INSERT INTO children VALUES (4, NULL, NULL)", CancellationToken.None);
        _ = await database.ExecuteSqlAsync("UPDATE children SET parent_id = 2 WHERE id = 3", CancellationToken.None);
        _ = await database.ExecuteSqlAsync("UPDATE children SET parent_id = NULL WHERE id = 3", CancellationToken.None);
        _ = await database.ExecuteSqlAsync("DELETE FROM children WHERE parent_id = 1", CancellationToken.None);
        _ = await database.ExecuteSqlAsync("DELETE FROM parents WHERE id = 1", CancellationToken.None);
        var counts = await database.Current.QuerySql(
            "SELECT (SELECT COUNT(*) FROM parents) AS parents, (SELECT COUNT(*) FROM children) AS children",
            CancellationToken.None).SingleAsync();
        await Assert.That(counts["parents"]).IsEqualTo(1L);
        await Assert.That(counts["children"]).IsEqualTo(RemainingChildren);
    }
}
