// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks that late Arrow stream failures never publish projected rows.</summary>
public sealed class ArrowAtomicFailureTests
{
    /// <summary>Persisted sensor identifiers.</summary>
    private static readonly TableDefinition<int, int> Sensors = new("sensors", static row => row);

    /// <summary>Fails while reading the final marker after a complete record has been projected.</summary>
    /// <param name="truncate">Remove the last byte or deny it through the byte budget.</param>
    /// <returns>Assertion completion after reopening the file.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task RejectsLateFailure(bool truncate)
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var path = Path.Combine(directory.FullName, "sensors.dbrx");
            var schema = new DatabaseSchema().Register(Sensors, StorageJsonContext.Default.Int32Array);
            long version;
            await using (var database = await DatabaseFile.OpenAsync(path, schema, CancellationToken.None))
            {
                version = await database.WriteAsync(
                    static async (transaction, token) =>
                    {
                        _ = await transaction.Create(Sensors).InsertAsync([0], token);
                    },
                    CancellationToken.None);
                await VerifyFailureAsync(database, truncate);
                await Assert.That(database.Current.Version).IsEqualTo(version);
                await Assert.That(database.Current.Open(Sensors).Current.Rows.Count).IsEqualTo(1);
            }

            await using var reopened = await DatabaseFile.OpenAsync(path, schema, CancellationToken.None);
            await Assert.That(reopened.Current.Version).IsEqualTo(version);
            var rows = reopened.Current.Open(Sensors).Current.Rows;
            await Assert.That(rows.Count).IsEqualTo(1);
            await Assert.That(rows[0]).IsEqualTo(0);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    /// <summary>Verifies the projected value and precise failure from the transaction.</summary>
    /// <param name="database">Seeded database.</param>
    /// <param name="truncate">Whether to truncate the marker.</param>
    /// <returns>Assertion completion.</returns>
    private static async Task VerifyFailureAsync(DatabaseFile database, bool truncate)
    {
        var source = new ArrowManagedBatch([new("id", false, sizeof(int), true, false)], [[1]], 0, 1);
        await using var stream = new MemoryStream();
        _ = await ArrowIpc.WriteStreamAsync(source, stream, CancellationToken.None);
        var limits = new ArrowReadLimits(truncate ? stream.Length : stream.Length - 1, 1, 1);
        if (truncate)
        {
            stream.SetLength(stream.Length - 1);
        }

        stream.Position = 0;
        var projected = 0;
        var write = database.WriteAsync(
            async (transaction, token) =>
            {
                _ = await transaction.Open(Sensors).InsertArrowStreamAsync(
                    stream,
                    limits,
                    (batch, index) =>
                    {
                        projected = (int)batch.GetValue(index, 0)!;
                        return projected;
                    },
                    token);
            },
            CancellationToken.None).AsTask();
        if (truncate)
        {
            await Assert.That(async () => await write).Throws<FormatException>();
        }
        else
        {
            await Assert.That(async () => await write).Throws<InvalidDataException>();
        }

        await Assert.That(projected).IsEqualTo(1);
        await Assert.That(stream.CanRead).IsTrue();
    }
}
