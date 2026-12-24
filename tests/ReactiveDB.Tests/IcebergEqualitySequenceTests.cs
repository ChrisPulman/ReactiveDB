// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace ReactiveDB.Tests;

/// <summary>Checks equality-delete sequence and field-ID matching.</summary>
public sealed class IcebergEqualitySequenceTests
{
    /// <summary>ID of the second distinct data value.</summary>
    private const int SecondId = 2;

    /// <summary>Iceberg field ID of the region field.</summary>
    private const int RegionFieldId = 2;

    /// <summary>First region value.</summary>
    private const string North = "north";

    /// <summary>Second region value.</summary>
    private const string South = "south";

    /// <summary>A newer equality delete removes all rows with the matching ID.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NewerDeleteRemovesMatchingIds()
    {
        var files = await IcebergEqualityFixture.CreateAsync();
        await AssertRowsAsync(files, [(SecondId, null), (null, North)]);
    }

    /// <summary>A delete at the data sequence does not apply.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SameSequenceDoesNotDelete()
    {
        var files = await IcebergEqualityFixture.CreateAsync(dataSequence: 2, deleteSequence: 2);
        await AssertAllRowsAsync(files);
    }

    /// <summary>An older delete does not apply.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task OlderSequenceDoesNotDelete()
    {
        var files = await IcebergEqualityFixture.CreateAsync(dataSequence: 2, deleteSequence: 1);
        await AssertAllRowsAsync(files);
    }

    /// <summary>A deleted manifest entry does not apply its equality delete.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task TombstoneDoesNotDelete()
    {
        var files = await IcebergEqualityFixture.CreateAsync(status: 2);
        await AssertAllRowsAsync(files);
    }

    /// <summary>Composite equality keys match by field ID even when IDs are reversed.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CompositeIdsMatchBothFields()
    {
        var files = await IcebergEqualityFixture.CreateAsync(ids: [RegionFieldId, 1]);
        await AssertRowsAsync(files, [(1, South), (SecondId, null), (null, North)]);
    }

    /// <summary>A region-only key deletes both rows with that region, including a null ID.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RegionOnlyMatchesAllRowsWithThatRegion()
    {
        var files = await IcebergEqualityFixture.CreateAsync(ids: [RegionFieldId]);
        await AssertRowsAsync(files, [(1, South), (SecondId, null)]);
    }

    /// <summary>Asserts all input rows remain in their original order.</summary>
    /// <param name="files">Fixture files.</param>
    /// <returns>Assertion completion.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Task AssertAllRowsAsync(Dictionary<string, byte[]> files) =>
        AssertRowsAsync(files, [(1, North), (1, South), (SecondId, null), (null, North)]);

    /// <summary>Asserts surviving values and their order.</summary>
    /// <param name="files">Fixture files.</param>
    /// <param name="expected">Expected IDs and regions.</param>
    /// <returns>Assertion completion.</returns>
    private static async Task AssertRowsAsync(Dictionary<string, byte[]> files, (int? Id, string? Region)[] expected)
    {
        var rows = new List<IReadOnlyDictionary<string, object?>>();
        await foreach (var row in IcebergEqualityFixture.ReadAsync(files))
        {
            rows.Add(row);
        }

        await Assert.That(rows.Count).IsEqualTo(expected.Length);
        for (var index = 0; index < expected.Length; index++)
        {
            await Assert.That(rows[index]["id"]).IsEqualTo(expected[index].Id);
            await Assert.That(rows[index]["region"]).IsEqualTo(expected[index].Region);
        }
    }
}
