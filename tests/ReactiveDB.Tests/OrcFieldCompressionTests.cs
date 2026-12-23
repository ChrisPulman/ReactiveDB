// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks compressed nested field projections preserve ancestor validity and skip sibling streams.</summary>
public sealed class OrcFieldCompressionTests
{
    /// <summary>The structure encoding kind.</summary>
    private const int StructKind = 12;

    /// <summary>The integer encoding kind.</summary>
    private const int IntKind = 3;

    /// <summary>The selected nested integer column.</summary>
    private const int KeepColumn = 2;

    /// <summary>The omitted sibling column.</summary>
    private const int DropColumn = 3;

    /// <summary>The selected root integer column.</summary>
    private const int IdColumn = 4;

    /// <summary>The row count.</summary>
    private const int Rows = 3;

    /// <summary>The selected payload value.</summary>
    private const int Answer = 42;

    /// <summary>The ancestor structure name.</summary>
    private const string Device = "device";

    /// <summary>The selected child name.</summary>
    private const string Keep = "keep";

    /// <summary>Every compressed codec supports nested nulls without decoding an excluded malformed sibling.</summary>
    /// <param name="codec">ORC compression kind.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(1)]
    [Arguments(2)]
    [Arguments(3)]
    [Arguments(4)]
    [Arguments(5)]
    public async Task CompressedNestedProjection(int codec)
    {
        var options = new OrcReadOptions { FieldPaths = [[Device, Keep], ["id"]] };
        await using var stream = Fixture(codec);
        var rows = await OrcFile.ReadAsync(stream, options, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(Rows);
        await Assert.That(string.Join(',', rows[0].Keys)).IsEqualTo("device,id");
        var first = (IReadOnlyDictionary<string, object?>)rows[0][Device]!;
        await Assert.That(first.Count).IsEqualTo(1);
        await Assert.That(first[Keep]).IsEqualTo(Answer);
        var second = (IReadOnlyDictionary<string, object?>)rows[1][Device]!;
        await Assert.That(second.Count).IsEqualTo(1);
        await Assert.That(second[Keep]).IsNull();
        await Assert.That(rows[2][Device]).IsNull();
        await using var batchStream = Fixture(codec);
        var batches = await OrcFile.ReadBatchesAsync(batchStream, options, CancellationToken.None).ToArrayAsync();
        var count = 0;
        foreach (var batch in batches)
        {
            var nested = batch.GetColumn(0).ToArray();
            var ids = batch.GetColumn(1).ToArray();
            for (var index = 0; index < batch.RowCount; index++)
            {
                await Assert.That(ids[index]).IsEqualTo(count + 1);
                if (nested[index] is IReadOnlyDictionary<string, object?> fields)
                {
                    await Assert.That(fields.Count).IsEqualTo(1);
                    await Assert.That(fields[Keep]).IsEqualTo(count == 0 ? (object)Answer : null);
                }
                else
                {
                    await Assert.That(count).IsEqualTo(Rows - 1);
                }

                count++;
            }
        }

        await Assert.That(count).IsEqualTo(Rows);
    }

    /// <summary>Builds compressed streams with selected fields separated by a malformed omitted sibling.</summary>
    /// <param name="codec">Compression framing.</param>
    /// <returns>The independent ORC container.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static MemoryStream Fixture(int codec) => OrcFixture.Create(
        Rows,
        [(StructKind, [1, IdColumn], [Device, "id"]), (StructKind, [KeepColumn, DropColumn], [Keep, "drop"]),
         (IntKind, [], []), (IntKind, [], []), (IntKind, [], [])],
        [(1, 0, [0xff, 0xc0]), (KeepColumn, 0, [0xff, 0x80]), (DropColumn, 1, [0xff]),
         (KeepColumn, 1, [0xff, 0x54]), (IdColumn, 1, [0xfd, 0x02, 0x04, 0x06])],
        [(0, 0), (0, 0), (0, 0), (0, 0), (0, 0)],
        codec: codec);
}
