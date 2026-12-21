// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using static ReactiveDB.Tests.SqlCatalogTestHelpers;

namespace ReactiveDB.Tests;

/// <summary>Checks imported SQLite unique constraints and their lookup indexes.</summary>
public sealed class SqliteImportUniqueTests
{
    /// <summary>Single-column unique lookup.</summary>
    private const string CodeQuery = "SELECT id FROM parents WHERE code = 'alpha'";

    /// <summary>Composite unique lookup.</summary>
    private const string PairQuery = "SELECT id FROM parents WHERE region = 'eu' AND serial = 10";

    /// <summary>Child unique lookup.</summary>
    private const string NoteQuery = "SELECT id FROM children WHERE note = 'one'";

    /// <summary>Planner scan kind for direct unique lookups.</summary>
    private const string UniqueIndex = "unique index";

    /// <summary>Rows in the source tables.</summary>
    private const long SourceRows = 5;

    /// <summary>Retains unique metadata, direct lookups, nullable keys and write enforcement.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task ImportedUniqueConstraintsRemainActive()
    {
        await using var stream = SqliteRelationalFixture.Open();
        await using var source = await SqliteSnapshot.OpenAsync(stream, true, CancellationToken.None);
        var db = new Database();
        var result = await SqliteMigration.ImportTablesAsync(db, source, ["parents", "children"], 1, CancellationToken.None);
        await Assert.That(result.Rows).IsEqualTo(SourceRows);
        await CheckMetadataAsync(db);
        foreach (var query in new[] { CodeQuery, PairQuery, NoteQuery })
        {
            await Assert.That(await SqlVectorizedFixture.PlanAsync(db, $"EXPLAIN {query}", "scan")).IsEqualTo(UniqueIndex);
            await Assert.That(await ReadAsync(db.Current, query)).IsEqualTo("1");
        }

        var before = db.Current;
        await Assert.That(async () => await db.ExecuteSqlAsync("INSERT INTO parents VALUES (3,'alpha','west',12)", CancellationToken.None))
            .Throws<InvalidOperationException>();
        await Assert.That(async () => await db.ExecuteSqlAsync("INSERT INTO parents VALUES (3,'gamma','eu',10)", CancellationToken.None))
            .Throws<InvalidOperationException>();
        await Assert.That(async () => await db.ExecuteSqlAsync("INSERT INTO children VALUES (4,NULL,'one')", CancellationToken.None))
            .Throws<InvalidOperationException>();
        await Assert.That(async () => await db.ExecuteSqlAsync("UPDATE parents SET code = 'alpha' WHERE id = 2", CancellationToken.None))
            .Throws<InvalidOperationException>();
        await Assert.That(async () => await db.ExecuteSqlAsync("UPDATE parents SET serial = 10 WHERE id = 2", CancellationToken.None))
            .Throws<InvalidOperationException>();
        await Assert.That(async () => await db.ExecuteSqlAsync("UPDATE children SET note = 'one' WHERE id = 2", CancellationToken.None))
            .Throws<InvalidOperationException>();
        await Assert.That(db.Current).IsSameReferenceAs(before);

        _ = await db.ExecuteSqlAsync("INSERT INTO parents VALUES (3,NULL,NULL,10), (4,NULL,NULL,10), (5,NULL,'eu',NULL), (6,NULL,'eu',NULL)", CancellationToken.None);
        _ = await db.ExecuteSqlAsync("INSERT INTO children VALUES (4,NULL,NULL)", CancellationToken.None);
        await Assert.That(await ReadAsync(db.Current, "SELECT COUNT(*) FROM parents WHERE code IS NULL")).IsEqualTo("4");
        await Assert.That(await ReadAsync(db.Current, "SELECT COUNT(*) FROM children WHERE note IS NULL")).IsEqualTo("2");
        await Assert.That(await ReadAsync(db.Current, CodeQuery)).IsEqualTo("1");
        await Assert.That(await ReadAsync(db.Current, PairQuery)).IsEqualTo("1");
    }

    /// <summary>Checks unique constraint metadata and composite column order.</summary>
    /// <param name="db">Imported database.</param>
    /// <returns>Completion.</returns>
    private static async Task CheckMetadataAsync(Database db)
    {
        var rows = await db.Current.QuerySql("SELECT table_name, constraint_column_names FROM reactivedb_constraints() WHERE constraint_type = 'UNIQUE'", CancellationToken.None).ToArrayAsync();
        var found = new HashSet<string>(StringComparer.Ordinal);
        foreach (var row in rows)
        {
            var columns = (IReadOnlyList<string>)row["constraint_column_names"]!;
            _ = found.Add($"{row["table_name"]}:{string.Join(',', columns)}");
        }

        const int expected = 3;
        await Assert.That(rows.Length).IsEqualTo(expected);
        await Assert.That(found.Contains("parents:code")).IsTrue();
        await Assert.That(found.Contains("parents:region,serial")).IsTrue();
        await Assert.That(found.Contains("children:note")).IsTrue();
    }
}
