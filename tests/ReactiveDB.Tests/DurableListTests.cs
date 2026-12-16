// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks durable SQL list columns and their query behavior.</summary>
public sealed class DurableListTests
{
    /// <summary>The number of rows in the fixture.</summary>
    private const int RowCount = 3;

    /// <summary>The number of expanded labels.</summary>
    private const int LabelCount = 3;

    /// <summary>The updated nested integer value.</summary>
    private const int UpdatedValue = 42;

    /// <summary>The updated decimal value.</summary>
    private const decimal UpdatedCost = 8.75M;

    /// <summary>Restores nested lists, nulls and updates from the journal and a checkpoint.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task ListsSurviveReplayAndCheckpoint()
    {
        var directory = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
        _ = Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, "database.dbrx");
        try
        {
            await using (var database = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None))
            {
                _ = await database.ExecuteSqlAsync("CREATE TABLE measurements (id INTEGER PRIMARY KEY, vals INTEGER[][], labels VARCHAR[], costs DECIMAL(8,2)[])", CancellationToken.None);
                const string insert = "INSERT INTO measurements VALUES (1, [[1, NULL], [2]], ['old', NULL], [1.25, NULL]), (2, [], [], []), (3, NULL, NULL, NULL)";
                _ = await database.ExecuteSqlAsync(insert, CancellationToken.None);
                _ = await database.ExecuteSqlAsync("UPDATE measurements SET vals = [[42, NULL], []], labels = ['new', NULL, 'last'], costs = [8.75, NULL] WHERE id = 1", CancellationToken.None);
            }

            await using (var database = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None))
            {
                await AssertValuesAsync(database);
                await database.CheckpointAsync(CancellationToken.None);
            }

            await using var restored = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None);
            await AssertValuesAsync(restored);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    /// <summary>Checks indexing and expansion after recovery.</summary>
    /// <param name="database">The reopened database.</param>
    /// <returns>The assertion task.</returns>
    private static async Task AssertValuesAsync(DatabaseFile database)
    {
        const string label = "label";
        const string query = "SELECT id, vals[1][1] AS value, vals[1][2] AS missing, array_length(vals) AS size, "
            + "array_length(vals[2]) AS inner_size, labels[1] AS label, costs[1] AS cost, costs[2] AS null_cost FROM measurements ORDER BY id";
        var rows = await database.Current.QuerySql(query, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(RowCount);
        await Assert.That(rows[0]["value"]).IsEqualTo(UpdatedValue);
        await Assert.That(rows[0]["missing"]).IsNull();
        await Assert.That(rows[0]["inner_size"]).IsEqualTo(0);
        await Assert.That(rows[0][label]).IsEqualTo("new");
        await Assert.That(rows[0]["cost"]).IsEqualTo(UpdatedCost);
        await Assert.That(rows[0]["null_cost"]).IsNull();
        await Assert.That(rows[1]["size"]).IsEqualTo(0);
        await Assert.That(rows[2]["size"]).IsNull();
        await Assert.That(rows[2][label]).IsNull();
        await Assert.That(rows[2]["cost"]).IsNull();

        var labels = await database.Current.QuerySql("SELECT unnest(labels) AS label FROM measurements", CancellationToken.None).ToArrayAsync();
        await Assert.That(labels.Length).IsEqualTo(LabelCount);
        await Assert.That(labels[0][label]).IsEqualTo("new");
        await Assert.That(labels[1][label]).IsNull();
        await Assert.That(labels[2][label]).IsEqualTo("last");
    }
}
