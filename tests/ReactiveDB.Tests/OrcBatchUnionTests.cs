// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks nested tagged unions and nulls in columnar ORC batches.</summary>
public sealed class OrcBatchUnionTests
{
    /// <summary>ORC struct kind.</summary>
    private const int StructKind = 12;

    /// <summary>ORC union kind.</summary>
    private const int UnionKind = 13;

    /// <summary>ORC integer kind.</summary>
    private const int IntegerKind = 3;

    /// <summary>Nested union column ordinal.</summary>
    private const int NestedColumn = 2;

    /// <summary>Direct integer branch column ordinal.</summary>
    private const int DirectColumn = 3;

    /// <summary>Nested integer branch column ordinal.</summary>
    private const int LeafColumn = 4;

    /// <summary>Number of logical rows.</summary>
    private const int RowCount = 4;

    /// <summary>Nested integer sample.</summary>
    private const int NestedValue = 7;

    /// <summary>Direct integer sample.</summary>
    private const int DirectValue = 42;

    /// <summary>Batch columns preserve both union levels and distinguish outer null from null branch payload.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task NestedUnionTagsAndNullsSurviveBatchRead()
    {
        await using var stream = Fixture();
        var batches = await OrcFile.ReadBatchesAsync(stream).ToArrayAsync();
        await Assert.That(batches.Length).IsEqualTo(1);
        var batch = batches[0];
        await Assert.That(batch.RowCount).IsEqualTo(RowCount);
        await Assert.That(batch.Offset).IsEqualTo(0UL);
        var values = batch.GetColumn(0).ToArray();
        await Assert.That(values.Length).IsEqualTo(RowCount);
        await Assert.That(values[0]).IsEqualTo(new OrcUnion(0, new OrcUnion(0, NestedValue)));
        await Assert.That(values[1]).IsNull();
        await Assert.That(values[2]).IsEqualTo(new OrcUnion(1, DirectValue));
        await Assert.That(values[3]).IsEqualTo(new OrcUnion(0, null));

        stream.Position = 0;
        var rows = await OrcFile.ReadAsync(stream).ToArrayAsync();
        for (var index = 0; index < rows.Length; index++)
        {
            await Assert.That(values[index]).IsEqualTo(rows[index]["value"]);
        }
    }

    /// <summary>Builds an independent ORC stream with parent validity and nested union validity.</summary>
    /// <returns>Readable container.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static MemoryStream Fixture() => OrcFixture.Create(
        RowCount,
        [(StructKind, [1], ["value"]), (UnionKind, [NestedColumn, DirectColumn], []), (UnionKind, [LeafColumn], []), (IntegerKind, [], []), (IntegerKind, [], [])],
        [(1, 0, [0xff, 0xb0]), (1, 1, [0xfd, 0, 1, 0]), (NestedColumn, 0, [0xff, 0x80]), (NestedColumn, 1, [0xff, 0]),
            (DirectColumn, 1, [0xff, 0x54]), (LeafColumn, 1, [0xff, 0x0e])],
        [(0, 0), (0, 0), (0, 0), (0, 0), (0, 0)]);
}
