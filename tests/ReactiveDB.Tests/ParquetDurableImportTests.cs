// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies durable publication across two separately decoded Parquet row groups.</summary>
public sealed class ParquetDurableImportTests
{
    /// <summary>Each row group contains one required INT32 value.</summary>
    private const int GroupCount = 2;

    /// <summary>Physical key column.</summary>
    private const string Identifier = "id";

    /// <summary>Persisted sensor keys.</summary>
    private static readonly TableDefinition<int, int> Sensors = new("sensors", static id => id);

    /// <summary>Reopens the file after either a complete import or a limit failure in the second group.</summary>
    /// <param name="rows">Allowed rows.</param>
    /// <param name="values">Allowed physical values.</param>
    /// <param name="bytes">Allowed uncompressed payload bytes.</param>
    /// <param name="corrupt">Whether the second group has a damaged payload.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(GroupCount, GroupCount, GroupCount * sizeof(int), true)]
    [Arguments(GroupCount, GroupCount, GroupCount * sizeof(int), false)]
    [Arguments(1, GroupCount, GroupCount * sizeof(int), false)]
    [Arguments(GroupCount, 1, GroupCount * sizeof(int), false)]
    [Arguments(GroupCount, GroupCount, sizeof(int), false)]
    public async Task ReopensAtomicImport(int rows, int values, int bytes, bool corrupt)
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var path = Path.Combine(directory.FullName, "sensors.dbrx");
            var schema = new DatabaseSchema().Register(Sensors, StorageJsonContext.Default.Int32Array);
            var complete = !corrupt && rows == GroupCount && values == GroupCount && bytes == GroupCount * sizeof(int);
            await using var source = new MemoryStream();
            await WriteGroupsAsync(source);
            if (corrupt)
            {
                const int trailerBytes = 8;
                var data = source.GetBuffer();
                var trailer = checked((int)source.Length - trailerBytes);
                var footerLength = System.Buffers.Binary.BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(trailer));
                data[trailer - footerLength - 1] ^= 1;
            }

            var limits = new ParquetReadLimits(source.Length, rows, values, bytes);
            long expectedVersion;
            await using (var database = await DatabaseFile.OpenAsync(path, schema, CancellationToken.None))
            {
                var version = await database.WriteAsync(
                    static async (transaction, token) =>
                    {
                        _ = await transaction.Create(Sensors).InsertAsync([0], token);
                    },
                    CancellationToken.None);
                expectedVersion = complete ? version + 1 : version;
                await VerifyImportAsync(database, source, limits, complete, corrupt);
                await Assert.That(database.Current.Version).IsEqualTo(expectedVersion);
                await Assert.That(database.Current.Open(Sensors).Current.Rows.Count).IsEqualTo(complete ? GroupCount + 1 : 1);
            }

            await using var reopened = await DatabaseFile.OpenAsync(path, schema, CancellationToken.None);
            await Assert.That(reopened.Current.Version).IsEqualTo(expectedVersion);
            var persisted = reopened.Current.Open(Sensors).Current.Rows;
            var expectedCount = complete ? GroupCount + 1 : 1;
            await Assert.That(persisted.Count).IsEqualTo(expectedCount);
            for (var id = 0; id < expectedCount; id++)
            {
                await Assert.That(persisted[id]).IsEqualTo(id);
            }
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    /// <summary>Confirms the first group reached the projector even on failure.</summary>
    /// <param name="database">Seeded destination.</param>
    /// <param name="source">Caller-owned input.</param>
    /// <param name="limits">Read budgets.</param>
    /// <param name="complete">Whether both groups are accepted.</param>
    /// <param name="corrupt">Whether the second checksum must fail.</param>
    /// <returns>Assertion completion.</returns>
    private static async Task VerifyImportAsync(DatabaseFile database, Stream source, ParquetReadLimits limits, bool complete, bool corrupt)
    {
        var projected = new List<int>();
        var write = database.WriteAsync(
            async (transaction, token) =>
            {
                _ = await transaction.Open(Sensors).InsertParquetAsync(
                    source,
                    limits,
                    row =>
                    {
                        var id = (int)row[Identifier]!;
                        projected.Add(id);
                        return id;
                    },
                    token);
            },
            CancellationToken.None).AsTask();
        if (complete)
        {
            _ = await write;
        }
        else if (corrupt)
        {
            await Assert.That(async () => await write).Throws<FormatException>();
        }
        else
        {
            await Assert.That(async () => await write).Throws<InvalidDataException>();
        }

        await Assert.That(projected.Count).IsEqualTo(complete ? GroupCount : 1);
        await Assert.That(projected[0]).IsEqualTo(1);
        await Assert.That(source.CanRead).IsTrue();
    }

    /// <summary>Creates a two-group file without optional definition levels or dictionary overhead.</summary>
    /// <param name="source">Output stream to rewind for import.</param>
    /// <returns>Writer completion.</returns>
    private static async Task WriteGroupsAsync(Stream source)
    {
        ParquetField[] fields = [ParquetField.Scalar(Identifier, typeof(int)).AsRequired()];
        IReadOnlyDictionary<string, object?>[] rows = [new Dictionary<string, object?> { [Identifier] = 1 }, new Dictionary<string, object?> { [Identifier] = GroupCount }];
        var options = new ParquetWriteOptions { RowGroupSize = 1, WritePageChecksums = true };
        _ = await Parquet.WriteFieldsAsync(rows.ToAsyncEnumerable(), fields, source, options, CancellationToken.None);
        source.Position = 0;
    }
}
