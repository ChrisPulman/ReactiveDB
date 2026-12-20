// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;

namespace ReactiveDB.Tests;

/// <summary>Verifies recovery of imported WITHOUT ROWID records.</summary>
public sealed class SqliteIndexDurableTests
{
    /// <summary>Imports composite keys and values, then recovers from a log or checkpoint.</summary>
    /// <param name="checkpoint">Whether to checkpoint before reopening.</param>
    /// <param name="atomic">Whether the migration uses one transaction.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments(false, false)]
    [Arguments(false, true)]
    [Arguments(true, false)]
    [Arguments(true, true)]
    public async Task RecoversCompositeKeysAndValues(bool checkpoint, bool atomic)
    {
        const int rowCount = 3;
        const int valueColumn = 2;
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var path = Path.Combine(directory.FullName, "events.dbrx");
            var table = new TableDefinition<string, string[]>("events", static row => $"{row[0]}:{row[1]}");
            var schema = new DatabaseSchema().Register(table, SqliteIndexDurableJson.Default.StringArrayArray);
            await using var stream = new MemoryStream(SqliteIndexFixtures.Small());
            await using var source = await SqliteSnapshot.OpenAsync(stream, true, CancellationToken.None);
            await using (var database = await DatabaseFile.OpenAsync(path, schema, CancellationToken.None))
            {
                var result = await SqliteMigration.ImportWithoutRowIdAsync(
                    database,
                    source,
                    "events",
                    table,
                    static row => [((long)row[0]!).ToString(CultureInfo.InvariantCulture), ((long)row[1]!).ToString(CultureInfo.InvariantCulture), (string)row[valueColumn]!],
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
            await Assert.That(rows["1:1"][valueColumn]).IsEqualTo("v1");
            await Assert.That(rows["1:2"][valueColumn]).IsEqualTo("v2");
            await Assert.That(rows["2:1"][valueColumn]).IsEqualTo("v1");
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }
}
