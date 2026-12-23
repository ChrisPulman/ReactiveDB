// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks computed tagged union writes and returned member projections.</summary>
public sealed class TaggedDmlTests
{
    /// <summary>Tag projection.</summary>
    private const string TagColumn = "tag";

    /// <summary>Active member projection.</summary>
    private const string ActiveColumn = "active";

    /// <summary>Inactive member projection.</summary>
    private const string InactiveColumn = "inactive";

    /// <summary>Number of written rows.</summary>
    private const int RowCount = 2;

    /// <summary>Computed update result.</summary>
    private const int UpdatedValue = 12;

    /// <summary>INSERT SELECT and computed UPDATE convert members before RETURNING evaluates tags and extracts.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task InsertSelectAndComputedUpdateReturnDeclaredTags()
    {
        var database = await CreateAsync();
        var inserted = await database.ExecuteReturningAsync(
            "INSERT INTO choices SELECT id, union_value(count := id + 1) FROM (VALUES (1),(2)) input(id) "
            + "RETURNING union_tag(choice) AS tag, union_extract(choice, 'Count') AS active, union_extract(choice, 'Text') AS inactive",
            CancellationToken.None);
        await Assert.That(inserted.Count).IsEqualTo(RowCount);
        foreach (var row in inserted)
        {
            await Assert.That(row[TagColumn]).IsEqualTo("Count");
            await Assert.That(row[InactiveColumn]).IsNull();
        }

        var updated = await database.ExecuteReturningAsync(
            "UPDATE choices SET choice = union_value(count := union_extract(choice, 'Count') + 10) WHERE id = 1 "
            + "RETURNING union_tag(choice) AS tag, union_extract(choice, 'Count') AS active, union_extract(choice, 'Text') AS inactive",
            CancellationToken.None);
        await Assert.That(updated.Count).IsEqualTo(1);
        await Assert.That(updated[0][TagColumn]).IsEqualTo("Count");
        await Assert.That(updated[0][ActiveColumn]).IsEqualTo(UpdatedValue);
        await Assert.That(updated[0][InactiveColumn]).IsNull();
    }

    /// <summary>A later conversion failure rolls back the complete INSERT SELECT or UPDATE statement.</summary>
    /// <param name="statement">Statement containing both a valid and an invalid computed union member.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("INSERT INTO choices SELECT id, union_value(count := value) FROM (VALUES (2,'42'),(3,'bad')) input(id,value)")]
    [Arguments("UPDATE choices SET choice = union_value(count := CASE WHEN id = 1 THEN '42' ELSE 'bad' END)")]
    public async Task ConversionFailureRollsBackStatement(string statement)
    {
        var database = await CreateAsync();
        _ = await database.ExecuteSqlAsync("INSERT INTO choices VALUES (1, union_value(text := 'before')), (4, union_value(text := 'stable'))", CancellationToken.None);
        var before = database.Current;
        await Assert.That(async () => await database.ExecuteReturningAsync(
            $"{statement} RETURNING union_tag(choice) AS tag",
            CancellationToken.None)).Throws<FormatException>();
        await Assert.That(database.Current).IsSameReferenceAs(before);
        var rows = await database.Current.QuerySql("SELECT union_extract(choice, 'Text') AS active FROM choices ORDER BY id", CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(RowCount);
        await Assert.That(rows[0][ActiveColumn]).IsEqualTo("before");
        await Assert.That(rows[1][ActiveColumn]).IsEqualTo("stable");
    }

    /// <summary>Creates the declared union destination.</summary>
    /// <returns>The database.</returns>
    private static async Task<Database> CreateAsync()
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("CREATE TABLE choices (id INTEGER PRIMARY KEY, choice UNION(Count INTEGER, Text VARCHAR))", CancellationToken.None);
        return database;
    }
}
