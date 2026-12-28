// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies atomic publication and recovery of typed Arrow stream imports.</summary>
public sealed class ArrowDurableImportTests
{
    /// <summary>Each of two records contains a pair of integer keys.</summary>
    private const int RowsPerBatch = 2;

    /// <summary>Total single-column cells and rows in the stream.</summary>
    private const int Rows = RowsPerBatch * 2;

    /// <summary>Reopens a database after importing two batches in a single table and database version.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task PublishesTwoBatchesOnce()
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var path = Path.Combine(directory.FullName, "readings.dbrx");
            var table = new TableDefinition<int, int>("readings", static id => id);
            var schema = new DatabaseSchema().Register(table, StorageJsonContext.Default.Int32Array);
            await using var stream = CreateStream();
            var limits = new ArrowReadLimits(stream.Length, Rows, Rows);
            await using (var database = await DatabaseFile.OpenAsync(path, schema, CancellationToken.None))
            {
                const int timeoutSeconds = TestHangGuard.Seconds;
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(timeoutSeconds));
                await using var updates = database.WatchAsync(timeout.Token).GetAsyncEnumerator();
                await Assert.That(await updates.MoveNextAsync()).IsTrue();
                var previous = updates.Current;
                _ = await database.WriteAsync(
                    async (transaction, token) =>
                    {
                        var target = transaction.Create(table);
                        var version = await target.InsertArrowStreamAsync(stream, limits, static (batch, row) => (int)batch.GetValue(row, 0)!, token);
                        await Assert.That(version).IsEqualTo(1L);
                    },
                    CancellationToken.None);
                await Assert.That(await updates.MoveNextAsync()).IsTrue();
                await Assert.That(updates.Current.Version).IsEqualTo(previous.Version + 1);
                await Assert.That(updates.Current.Open(table).Current.Rows.Count).IsEqualTo(Rows);
                await Assert.That(database.Current.Version).IsEqualTo(updates.Current.Version);
            }

            await using var restored = await DatabaseFile.OpenAsync(path, schema, CancellationToken.None);
            var snapshot = restored.Current.Open(table).Current;
            await Assert.That(snapshot.Version).IsEqualTo(1L);
            await Assert.That(snapshot.Rows.Count).IsEqualTo(Rows);
            for (var key = 1; key <= Rows; key++)
            {
                await Assert.That(snapshot.Rows[key]).IsEqualTo(key);
            }
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    /// <summary>Encodes two independent record batches without relying on writer chunk sizes.</summary>
    /// <returns>A single-column signed integer stream.</returns>
    private static MemoryStream CreateStream()
    {
        const int bits = 32;
        const int third = 3;
        const int length = RowsPerBatch * sizeof(int);
        var field = ArrowFlatBuilder.IntField("id", bits, false);
        var header = ArrowFlatBuilder.Batch(RowsPerBatch, [RowsPerBatch, 0], [0, 0, 0, length]);
        return new([
            .. ArrowFlatBuilder.SchemaFrame(field),
            .. ArrowFlatBuilder.BatchFrame(header, [1, 0, 0, 0, RowsPerBatch, 0, 0, 0]),
            .. ArrowFlatBuilder.BatchFrame(header, [third, 0, 0, 0, Rows, 0, 0, 0]),
        ]);
    }
}
