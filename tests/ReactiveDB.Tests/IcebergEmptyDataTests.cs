// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks empty Avro data files within Iceberg manifest traversal.</summary>
public sealed class IcebergEmptyDataTests
{
    /// <summary>Empty file record schema compatible with the nonempty fixture.</summary>
    private const string Schema = """{"type":"record","name":"Data","fields":[{"name":"v","type":"int"}]}""";

    /// <summary>Returns no rows for a valid empty Avro container.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task EmptyAvroFileProducesNoRows()
    {
        var empty = await EmptyAvroAsync();
        var files = await IcebergMixedFixture.FilesAsync(("empty.data", "AVRO", empty, 0L));
        var rows = await IcebergMixedFixture.ReadAsync(files, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(0);
    }

    /// <summary>Continues through empty Avro containers before and after nonempty data.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task EmptyAvroDoesNotStopLaterFiles()
    {
        const long count = 2;
        var empty = await EmptyAvroAsync();
        var populated = await IcebergMixedFixture.AvroAsync(AvroCodec.None);
        var files = await IcebergMixedFixture.FilesAsync(
            ("before.bin", "avro", empty, 0L),
            ("populated.bin", "AvRo", populated, count),
            ("after.bin", "AVRO", empty, 0L));
        var rows = await IcebergMixedFixture.ReadAsync(files, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo((int)count);
        await Assert.That(rows[0]["v"]).IsEqualTo(1);
        await Assert.That(rows[1]["v"]).IsEqualTo((int)count);
    }

    /// <summary>Writes an independently valid Avro container containing no records.</summary>
    /// <returns>Complete container bytes.</returns>
    private static async Task<byte[]> EmptyAvroAsync()
    {
        IReadOnlyDictionary<string, object?>[] rows = [];
        await using var output = new MemoryStream();
        await AvroFile.WriteAsync(output, Schema, rows.ToAsyncEnumerable(), AvroCodec.None, CancellationToken.None);
        return output.ToArray();
    }
}
