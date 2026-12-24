// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks independent equality groups and repeated sequence groups.</summary>
public sealed class IcebergEqualityMultiTests
{
    /// <summary>Region equality field ID.</summary>
    private const int RegionId = 2;

    /// <summary>Sequence newer than the data.</summary>
    private const long NewerSequence = 3;

    /// <summary>Sequence equal to the data.</summary>
    private const long DataSequence = 2;

    /// <summary>Surviving identifier.</summary>
    private const int SurvivingId = 2;

    /// <summary>Rows remaining after region deletion.</summary>
    private const int RegionSurvivorCount = 2;

    /// <summary>Equality delete content code.</summary>
    private const int EqualityContent = 2;

    /// <summary>Different field groups combine their matches with logical OR.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DifferentEqualityGroupsDeleteEitherMatch()
    {
        var files = await IcebergEqualityFixture.CreateAsync();
        files["more"] = files["keys"];
        files["deletes"] = await DeletesAsync(files["keys"].Length, 1, NewerSequence, NewerSequence);
        var rows = await IcebergEqualityFixture.ReadAsync(files).ToListAsync();
        await Assert.That(rows.Count).IsEqualTo(1);
        await Assert.That(rows[0]["id"]).IsEqualTo(SurvivingId);
    }

    /// <summary>An earlier eligible group remains effective after a duplicate with an ineligible sequence.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RepeatedEqualityGroupRetainsHighestSequence()
    {
        var files = await IcebergEqualityFixture.CreateAsync();
        files["more"] = files["keys"];
        files["deletes"] = await DeletesAsync(files["keys"].Length, RegionId, NewerSequence, DataSequence);
        var rows = await IcebergEqualityFixture.ReadAsync(files).ToListAsync();
        await Assert.That(rows.Count).IsEqualTo(RegionSurvivorCount);
        foreach (var row in rows)
        {
            await Assert.That(Equals(row["region"], "north")).IsFalse();
        }
    }

    /// <summary>Encodes two delete files with explicit per-entry sequence numbers.</summary>
    /// <param name="length">Equality payload length.</param>
    /// <param name="firstId">First equality field ID.</param>
    /// <param name="firstSequence">First entry sequence.</param>
    /// <param name="secondSequence">Second entry sequence.</param>
    /// <returns>Encoded delete manifest.</returns>
    private static async Task<byte[]> DeletesAsync(long length, int firstId, long firstSequence, long secondSequence)
    {
        const string schema = """{"type":"record","name":"manifest_entry","fields":[{"name":"status","type":"int"},{"name":"sequence_number","type":"long"},{"name":"data_file","type":{"type":"record","name":"data_file","fields":[{"name":"content","type":"int"},{"name":"file_path","type":"string"},{"name":"file_format","type":"string"},{"name":"record_count","type":"long"},{"name":"file_size_in_bytes","type":"long"},{"name":"equality_ids","type":{"type":"array","items":"int"}}]}}]}""";
        IReadOnlyDictionary<string, object?>[] entries = [Entry("keys", firstId, firstSequence), Entry("more", RegionId, secondSequence)];
        await using var stream = new MemoryStream();
        await AvroFile.WriteAsync(stream, schema, entries.ToAsyncEnumerable(), AvroCodec.None, CancellationToken.None);
        return stream.ToArray();

        Dictionary<string, object?> Entry(string path, int fieldId, long sequence) => new()
        {
            ["status"] = 1,
            ["sequence_number"] = sequence,
            ["data_file"] = new Dictionary<string, object?>
            {
                ["content"] = EqualityContent,
                ["file_path"] = path,
                ["file_format"] = "AVRO",
                ["record_count"] = 1L,
                ["file_size_in_bytes"] = length,
                ["equality_ids"] = new object?[] { fieldId },
            },
        };
    }
}
