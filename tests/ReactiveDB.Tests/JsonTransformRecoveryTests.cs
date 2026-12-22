// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks recovery of tables created from JSON transformations.</summary>
public sealed class JsonTransformRecoveryTests
{
    /// <summary>Expected populated row count.</summary>
    private const int RowCount = 2;

    /// <summary>Preserves a literal list schema through recovery and subsequent writes.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task LiteralListSchemaSurvivesCheckpointAndAppend()
    {
        var directory = Directory.CreateTempSubdirectory();
        var path = Path.Combine(directory.FullName, "transform.dbrx");
        var token = CancellationToken.None;
        try
        {
            await using (var database = await DatabaseFile.OpenAsync(path, new(), token))
            {
                _ = await database.ExecuteSqlAsync("CREATE TABLE transformed AS SELECT from_json('[1,2,null]', '[\"BIGINT\"]') AS items", token);
                await CheckAsync(database, appended: false);
                await database.CheckpointAsync(token);
            }

            await using (var database = await DatabaseFile.OpenAsync(path, new(), token))
            {
                await CheckAsync(database, appended: false);
                _ = await database.ExecuteSqlAsync("INSERT INTO transformed VALUES (from_json('[7,8]', '[\"BIGINT\"]'))", token);
                await CheckAsync(database, appended: true);
            }

            await using var restored = await DatabaseFile.OpenAsync(path, new(), token);
            await CheckAsync(restored, appended: true);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    /// <summary>Checks the persisted list type and transformed values.</summary>
    /// <param name="database">Database to inspect.</param>
    /// <param name="appended">Whether the second row has been inserted.</param>
    /// <returns>Verification completion.</returns>
    private static async Task CheckAsync(DatabaseFile database, bool appended)
    {
        var token = CancellationToken.None;
        var schema = await database.Current.QuerySql("DESCRIBE transformed", token).SingleAsync();
        await Assert.That(schema["column_type"]).IsEqualTo("BIGINT[]");
        var rows = await database.Current.QuerySql("SELECT to_json(items) AS value FROM transformed ORDER BY len(items) DESC", token).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(appended ? RowCount : 1);
        await Assert.That(rows[0]["value"]).IsEqualTo("[1,2,null]");
        if (appended)
        {
            await Assert.That(rows[1]["value"]).IsEqualTo("[7,8]");
        }
    }
}
