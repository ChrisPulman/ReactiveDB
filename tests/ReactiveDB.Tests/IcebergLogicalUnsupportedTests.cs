// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks unsupported logical values in Iceberg equality deletes.</summary>
public sealed class IcebergLogicalUnsupportedTests
{
    /// <summary>Rejects nanosecond timestamps as equality-delete keys.</summary>
    /// <param name="logical">The Avro nanosecond timestamp annotation.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("timestamp-nanos")]
    [Arguments("local-timestamp-nanos")]
    public async Task NanosecondTimestampKeysAreRejected(string logical)
    {
        var schema = $$$"""{"type":"record","name":"equality_delete","fields":[{"name":"old_id","type":{"type":"long","logicalType":"{{{logical}}}"}}]}""";
        IReadOnlyDictionary<string, object?>[] keys = [new Dictionary<string, object?> { ["old_id"] = 1L }];
        await using var stream = new MemoryStream();
        await AvroFile.WriteAsync(stream, schema, keys.ToAsyncEnumerable(), AvroCodec.None, CancellationToken.None);
        var files = await IcebergEqualityFixture.CreateAsync();
        files["keys"] = stream.ToArray();
        await using var cursor = IcebergEqualityFixture.ReadAsync(files).GetAsyncEnumerator();

        await Assert.That(async () => await cursor.MoveNextAsync()).Throws<NotSupportedException>();
    }
}
