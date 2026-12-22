// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks recursive comparison policy propagation through persisted view definitions.</summary>
public sealed class RecursivePolicyViewTests
{
    /// <summary>Renamed union outputs retain their policy through joins and recovery.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task RenamedUnionViewPreservesPolicyAfterCheckpointAndReopen()
    {
        var directory = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
        _ = Directory.CreateDirectory(directory);
        try
        {
            var path = Path.Combine(directory, "database.dbrx");
            var token = CancellationToken.None;
            await using (var database = await DatabaseFile.OpenAsync(path, new(), token))
            {
                _ = await database.ExecuteSqlAsync("CREATE TABLE inputs (value TEXT)", token);
                _ = await database.ExecuteSqlAsync("INSERT INTO inputs VALUES ('É'), ('e')", token);
                _ = await database.ExecuteSqlAsync("CREATE VIEW renamed (label) AS SELECT value COLLATE nocase.noaccent AS original FROM inputs UNION ALL SELECT value AS other FROM inputs", token);
                await AssertViewAsync(database);
                await database.CheckpointAsync(token);
            }

            await using var reopened = await DatabaseFile.OpenAsync(path, new(), token);
            await AssertViewAsync(reopened);
            _ = await reopened.ExecuteSqlAsync("INSERT INTO inputs VALUES ('E')", token);
            await AssertViewAsync(reopened);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    /// <summary>Checks predicates, joins and duplicate elimination consume the renamed policy.</summary>
    /// <param name="database">The open database.</param>
    /// <returns>The assertion task.</returns>
    private static async Task AssertViewAsync(DatabaseFile database)
    {
        const string sql = "SELECT DISTINCT v.label FROM renamed v JOIN (SELECT 'e' AS key_value) d ON v.label = d.key_value WHERE v.label = 'e' AND v.label IN ('e') AND v.label BETWEEN 'e' AND 'e'";
        var rows = await database.Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(rows[0]["label"]).IsEqualTo("É");
    }
}
