// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks nested ORC projection metadata and nullable structs after row-window slicing.</summary>
public sealed class OrcFieldWindowTests
{
    /// <summary>ORC struct kind.</summary>
    private const int StructKind = 12;

    /// <summary>ORC integer kind.</summary>
    private const int IntKind = 3;

    /// <summary>Physical row count.</summary>
    private const int RowCount = 4;

    /// <summary>Nested struct column id.</summary>
    private const int DeviceId = 2;

    /// <summary>Unselected child column id.</summary>
    private const int XId = 3;

    /// <summary>Selected child column id.</summary>
    private const int YId = 4;

    /// <summary>First selected nested integer.</summary>
    private const int FirstNested = 8;

    /// <summary>Nested root name.</summary>
    private const string Device = "device";

    /// <summary>Flat root name.</summary>
    private const string Id = "id";

    /// <summary>Selected nested child name.</summary>
    private const string Y = "y";

    /// <summary>Sliced batches preserve requested root order and null parent rows without decoding omitted children.</summary>
    /// <param name="offset">Skipped physical rows.</param>
    /// <param name="limit">Maximum selected rows.</param>
    /// <param name="expected">Expected total batch row count.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(0L, 4L, RowCount)]
    [Arguments(1L, 2L, 2)]
    [Arguments(2L, 99L, 2)]
    [Arguments(4L, 1L, 0)]
    [Arguments(0L, 0L, 0)]
    public async Task SlicedNestedBatchesRetainMetadata(long offset, long limit, int expected)
    {
        await using var stream = Fixture();
        var options = new OrcReadOptions { FieldPaths = [[Device, Y], [Id]], Offset = offset, Limit = limit };
        var count = 0;
        await foreach (var batch in OrcFile.ReadBatchesAsync(stream, options, CancellationToken.None))
        {
            await Assert.That(batch.FieldNames.Count).IsEqualTo(DeviceId);
            await Assert.That(batch.FieldNames[0]).IsEqualTo(Device);
            await Assert.That(batch.FieldNames[1]).IsEqualTo(Id);
            var nested = batch.GetColumn(0);
            var ids = batch.GetColumn(1);
            await Assert.That(nested.Length).IsEqualTo(batch.RowCount);
            await Assert.That(ids.Length).IsEqualTo(batch.RowCount);
            for (var index = 0; index < batch.RowCount; index++)
            {
                var physical = (int)offset + count;
                await Assert.That(ids.Span[index]).IsEqualTo(physical + 1);
                if (physical % DeviceId != 0)
                {
                    await Assert.That(nested.Span[index]).IsNull();
                }
                else
                {
                    var value = (IReadOnlyDictionary<string, object?>)nested.Span[index]!;
                    await Assert.That(value.Count).IsEqualTo(1);
                    await Assert.That(value[Y]).IsEqualTo(FirstNested + physical);
                }

                count++;
            }
        }

        await Assert.That(count).IsEqualTo(expected);
        await Assert.That(stream.CanRead).IsTrue();
    }

    /// <summary>Builds nullable parents with two child values and deliberately invalid omitted-child data.</summary>
    /// <returns>Independent four-row ORC container.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static MemoryStream Fixture() => OrcFixture.Create(
        RowCount,
        [(StructKind, [1, DeviceId], [Id, Device]), (IntKind, [], []), (StructKind, [XId, YId], ["x", Y]), (IntKind, [], []), (IntKind, [], [])],
        [(1, 1, [0xfc, 0x02, 0x04, 0x06, 0x08]), (DeviceId, 0, [0xff, 0xa0]), (XId, 1, [0xff]), (YId, 1, [0xfe, 0x10, 0x14])],
        [(0, 0), (0, 0), (0, 0), (0, 0), (0, 0)]);
}
