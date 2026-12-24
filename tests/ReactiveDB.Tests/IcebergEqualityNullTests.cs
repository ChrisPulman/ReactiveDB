// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks equality deletes with nullable and composite keys.</summary>
public sealed class IcebergEqualityNullTests
{
    /// <summary>Region field name.</summary>
    private const string Region = "region";

    /// <summary>Northern region value.</summary>
    private const string North = "north";

    /// <summary>Southern region value.</summary>
    private const string South = "south";

    /// <summary>Field identifier for the region.</summary>
    private const int RegionId = 2;

    /// <summary>Identifier of the row with a null region.</summary>
    private const int NullRegionId = 2;

    /// <summary>Index of the third data row.</summary>
    private const int ThirdRow = 2;

    /// <summary>Surviving rows after deleting one row.</summary>
    private const int ThreeSurvivors = 3;

    /// <summary>Surviving rows after deleting two rows.</summary>
    private const int TwoSurvivors = 2;

    /// <summary>Number of keys in the duplicate-key fixture.</summary>
    private const int DuplicateKeyCount = 3;

    /// <summary>Delete schema preserves field identifiers even when the identifier column is renamed.</summary>
    private const string Schema = """
        {"type":"record","name":"DeleteKeys","fields":[
          {"name":"old_id","type":["null","int"],"field-id":1},
          {"name":"region","type":["null","string"],"field-id":2}]}
        """;

    /// <summary>A null equality key deletes the row whose identifier is null.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NullIdentifierMatchesNull()
    {
        var files = await IcebergEqualityFixture.CreateAsync();
        files["keys"] = await WriteKeysAsync([(null, North)]);
        var rows = await ReadRowsAsync(files);

        await Assert.That(rows.Count).IsEqualTo(ThreeSurvivors);
        await Assert.That(rows[0]["id"]).IsEqualTo(1);
        await Assert.That(rows[0][Region]).IsEqualTo(North);
        await Assert.That(rows[1]["id"]).IsEqualTo(1);
        await Assert.That(rows[1][Region]).IsEqualTo(South);
        await Assert.That(rows[ThirdRow]["id"]).IsEqualTo(NullRegionId);
        await Assert.That(rows[ThirdRow][Region]).IsNull();
    }

    /// <summary>A composite key matches null in the identifier without deleting other northern rows.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CompositeNullIdentifierMatchesOnlyWholeKey()
    {
        var files = await IcebergEqualityFixture.CreateAsync(ids: [1, RegionId]);
        files["keys"] = await WriteKeysAsync([(null, North)]);
        var rows = await ReadRowsAsync(files);

        await Assert.That(rows.Count).IsEqualTo(ThreeSurvivors);
        await Assert.That(rows[0][Region]).IsEqualTo(North);
        await Assert.That(rows[1][Region]).IsEqualTo(South);
        await Assert.That(rows[ThirdRow]["id"]).IsEqualTo(NullRegionId);
        await Assert.That(rows[ThirdRow][Region]).IsNull();
    }

    /// <summary>Multiple keys and repeated keys delete each matching row only once, including a null region.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CompositeKeysMatchNullRegionAndIgnoreDuplicates()
    {
        var files = await IcebergEqualityFixture.CreateAsync(ids: [1, RegionId], count: DuplicateKeyCount);
        files["keys"] = await WriteKeysAsync([(1, North), (NullRegionId, null), (NullRegionId, null)]);
        var rows = await ReadRowsAsync(files);

        await Assert.That(rows.Count).IsEqualTo(TwoSurvivors);
        await Assert.That(rows[0]["id"]).IsEqualTo(1);
        await Assert.That(rows[0][Region]).IsEqualTo(South);
        await Assert.That(rows[1]["id"]).IsNull();
        await Assert.That(rows[1][Region]).IsEqualTo(North);
    }

    /// <summary>Encodes delete records in an Avro object container.</summary>
    /// <param name="keys">Identifier and region values for each delete.</param>
    /// <returns>Encoded container bytes.</returns>
    private static async Task<byte[]> WriteKeysAsync((int? Id, string? Region)[] keys)
    {
        await using var stream = new MemoryStream();
        await AvroFile.WriteAsync(stream, Schema, Records(keys));
        return stream.ToArray();
    }

    /// <summary>Provides the delete records to the Avro writer.</summary>
    /// <param name="keys">Identifier and region values.</param>
    /// <returns>Delete records.</returns>
    private static async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> Records((int? Id, string? Region)[] keys)
    {
        await Task.CompletedTask;
        foreach (var key in keys)
        {
            yield return new Dictionary<string, object?> { ["old_id"] = key.Id, [Region] = key.Region };
        }
    }

    /// <summary>Collects the surviving rows.</summary>
    /// <param name="files">Table fixture files.</param>
    /// <returns>Surviving rows in data-file order.</returns>
    private static async Task<List<IReadOnlyDictionary<string, object?>>> ReadRowsAsync(Dictionary<string, byte[]> files)
    {
        var rows = new List<IReadOnlyDictionary<string, object?>>();
        await foreach (var row in IcebergEqualityFixture.ReadAsync(files))
        {
            rows.Add(row);
        }

        return rows;
    }
}
