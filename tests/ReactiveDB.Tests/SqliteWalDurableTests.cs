// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;

namespace ReactiveDB.Tests;

/// <summary>Verifies durable migration of committed SQLite WAL values.</summary>
public sealed class SqliteWalDurableTests
{
    /// <summary>Recovers WAL updates and inserts from a journal or checkpoint.</summary>
    /// <param name="checkpoint">Whether to checkpoint the imported database.</param>
    /// <param name="atomic">Whether to import in one transaction.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments(false, false)]
    [Arguments(false, true)]
    [Arguments(true, false)]
    [Arguments(true, true)]
    public async Task RecoversCommittedWalValues(bool checkpoint, bool atomic)
    {
        const int rowCount = 2;
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var path = Path.Combine(directory.FullName, "readings.dbrx");
            var table = new TableDefinition<string, string[]>("readings", static row => row[0]);
            var schema = new DatabaseSchema().Register(table, SqliteIndexDurableJson.Default.StringArrayArray);
            await using var databaseStream = new MemoryStream(SqliteWalFixture.Database());
            await using var walStream = new MemoryStream(SqliteWalFixture.Wal());
            await using var source = await SqliteSnapshot.OpenWalAsync(databaseStream, walStream, true, CancellationToken.None);
            await using (var database = await DatabaseFile.OpenAsync(path, schema, CancellationToken.None))
            {
                var result = await SqliteMigration.ImportAsync(
                    database,
                    source,
                    "readings",
                    table,
                    static row => [row.RowId.ToString(CultureInfo.InvariantCulture), (string)row.Values[1]!],
                    new() { Atomic = atomic, BatchRows = 1, ExpectedRows = rowCount, ExpectedColumns = rowCount },
                    CancellationToken.None);
                await Assert.That(result.Rows).IsEqualTo(rowCount);
                if (checkpoint)
                {
                    await database.CheckpointAsync(CancellationToken.None);
                }
            }

            await using var restored = await DatabaseFile.OpenAsync(path, schema, CancellationToken.None);
            var rows = restored.Current.Open(table).Current.Rows;
            await Assert.That(rows.Count).IsEqualTo(rowCount);
            await Assert.That(rows["1"][1]).IsEqualTo("after");
            await Assert.That(rows["2"][1]).IsEqualTo("second");
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }
}
