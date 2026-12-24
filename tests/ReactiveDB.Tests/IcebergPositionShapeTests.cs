// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks malformed Iceberg position-delete record shapes.</summary>
public sealed class IcebergPositionShapeTests
{
    /// <summary>Position-delete file path field.</summary>
    private const string FilePath = "file_path";

    /// <summary>Rejects a position-delete record without a position.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task MissingPositionThrows()
    {
        const string schema = """{"type":"record","name":"position_delete","fields":[{"name":"file_path","type":"string"}]}""";
        await AssertInvalidAsync(schema, new Dictionary<string, object?> { [FilePath] = "data" });
    }

    /// <summary>Rejects a position-delete record without a data file path.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task MissingFilePathThrows()
    {
        const string schema = """{"type":"record","name":"position_delete","fields":[{"name":"pos","type":"long"}]}""";
        await AssertInvalidAsync(schema, new Dictionary<string, object?> { ["pos"] = 1L });
    }

    /// <summary>Rejects a negative row position.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NegativePositionThrows()
    {
        const string schema = """{"type":"record","name":"position_delete","fields":[{"name":"file_path","type":"string"},{"name":"pos","type":"long"}]}""";
        await AssertInvalidAsync(schema, new Dictionary<string, object?> { [FilePath] = "data", ["pos"] = -1L });
    }

    /// <summary>Rejects required fields that exist only in the nested row payload.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NestedRowFieldsDoNotReplacePositionFields()
    {
        const string schema = """{"type":"record","name":"position_delete","fields":[{"name":"row","type":{"type":"record","name":"data_row","fields":[{"name":"file_path","type":"string"},{"name":"pos","type":"long"}]}}]}""";
        await AssertInvalidAsync(schema, new Dictionary<string, object?> { ["row"] = new Dictionary<string, object?> { [FilePath] = "data", ["pos"] = 1L } });
    }

    /// <summary>Replaces the position-delete file with a valid container holding a malformed record.</summary>
    /// <param name="schema">Avro record schema.</param>
    /// <param name="row">Position-delete record.</param>
    /// <returns>Test completion.</returns>
    private static async Task AssertInvalidAsync(string schema, IReadOnlyDictionary<string, object?> row)
    {
        var files = await IcebergPositionFixture.CreateAsync();
        await using var stream = new MemoryStream();
        IReadOnlyDictionary<string, object?>[] rows = [row];
        await AvroFile.WriteAsync(stream, schema, rows.ToAsyncEnumerable(), AvroCodec.None, CancellationToken.None);
        files["positions"] = stream.ToArray();
        await Assert.That(async () => await IcebergMixedFixture.ReadAsync(files, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
    }
}
