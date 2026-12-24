// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks whole-union projection and invalid nested traversal.</summary>
public sealed class OrcFieldUnionTests
{
    /// <summary>ORC struct kind.</summary>
    private const int StructKind = 12;

    /// <summary>ORC union kind.</summary>
    private const int UnionKind = 13;

    /// <summary>ORC integer kind.</summary>
    private const int IntegerKind = 3;

    /// <summary>Outer union column.</summary>
    private const int OuterUnion = 2;

    /// <summary>Nested union column.</summary>
    private const int NestedUnion = 3;

    /// <summary>Direct integer branch column.</summary>
    private const int DirectColumn = 4;

    /// <summary>Nested integer branch column.</summary>
    private const int NestedColumn = 5;

    /// <summary>Unselected scalar sibling column.</summary>
    private const int ScalarColumn = 6;

    /// <summary>Unselected root sibling column.</summary>
    private const int RootSibling = 7;

    /// <summary>Logical rows in the fixture.</summary>
    private const int RowCount = 4;

    /// <summary>Index of the direct union value.</summary>
    private const int DirectIndex = 2;

    /// <summary>Index of the null nested union value.</summary>
    private const int NullBranchIndex = 3;

    /// <summary>Nested branch payload.</summary>
    private const int NestedValue = 7;

    /// <summary>Direct branch payload.</summary>
    private const int DirectValue = 42;

    /// <summary>Parent struct name.</summary>
    private const string Parent = "payload";

    /// <summary>Union field name.</summary>
    private const string Choice = "choice";

    /// <summary>Projects a nested union as a whole while skipping malformed sibling streams.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task WholeNestedUnionAcrossRowsAndBatches()
    {
        var options = new OrcReadOptions { FieldPaths = [[Parent, Choice]] };
        await using var stream = Fixture();
        var rows = await OrcFile.ReadAsync(stream, options, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(RowCount);
        foreach (var row in rows)
        {
            await Assert.That(row.Count).IsEqualTo(1);
        }

        var first = (IReadOnlyDictionary<string, object?>)rows[0][Parent]!;
        var second = (IReadOnlyDictionary<string, object?>)rows[1][Parent]!;
        var third = (IReadOnlyDictionary<string, object?>)rows[DirectIndex][Parent]!;
        var fourth = (IReadOnlyDictionary<string, object?>)rows[NullBranchIndex][Parent]!;
        await Assert.That(first.Count).IsEqualTo(1);
        await Assert.That(first[Choice]).IsEqualTo(new OrcUnion(0, new OrcUnion(0, NestedValue)));
        await Assert.That(second[Choice]).IsNull();
        await Assert.That(third[Choice]).IsEqualTo(new OrcUnion(1, DirectValue));
        await Assert.That(fourth[Choice]).IsEqualTo(new OrcUnion(0, null));

        stream.Position = 0;
        var batch = await OrcFile.ReadBatchesAsync(stream, options, CancellationToken.None).SingleAsync();
        await Assert.That(batch.RowCount).IsEqualTo(RowCount);
        var values = batch.GetColumn(0).ToArray();
        for (var i = 0; i < values.Length; i++)
        {
            var projected = (IReadOnlyDictionary<string, object?>)values[i]!;
            var row = (IReadOnlyDictionary<string, object?>)rows[i][Parent]!;
            await Assert.That(projected.Count).IsEqualTo(1);
            await Assert.That(projected[Choice]).IsEqualTo(row[Choice]);
        }
    }

    /// <summary>Rejects traversal into a union or scalar even when no rows are requested.</summary>
    /// <param name="field">Union or scalar field.</param>
    /// <param name="zeroLimit">Whether the requested limit is zero.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("choice", false)]
    [Arguments("choice", true)]
    [Arguments("count", false)]
    [Arguments("count", true)]
    public async Task DescendingUnionOrScalarFails(string field, bool zeroLimit)
    {
        var options = new OrcReadOptions { FieldPaths = [[Parent, field, "child"]], Limit = zeroLimit ? 0 : null };
        await using var rows = Fixture();
        await Assert.That(async () => await OrcFile.ReadAsync(rows, options, CancellationToken.None).ToArrayAsync()).Throws<KeyNotFoundException>();
        await using var batches = Fixture();
        await Assert.That(async () => await OrcFile.ReadBatchesAsync(batches, options, CancellationToken.None).ToArrayAsync()).Throws<KeyNotFoundException>();
    }

    /// <summary>Builds a nested union with nulls and malformed unselected siblings.</summary>
    /// <returns>A readable ORC fixture.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static MemoryStream Fixture() => OrcFixture.Create(
        RowCount,
        [(StructKind, [1, RootSibling], [Parent, "broken"]), (StructKind, [OuterUnion, ScalarColumn], [Choice, "count"]),
            (UnionKind, [NestedUnion, DirectColumn], []), (UnionKind, [NestedColumn], []), (IntegerKind, [], []),
            (IntegerKind, [], []), (IntegerKind, [], []), (IntegerKind, [], [])],
        [(OuterUnion, 0, [0xff, 0xb0]), (OuterUnion, 1, [0xfd, 0, 1, 0]), (NestedUnion, 0, [0xff, 0x80]),
            (NestedUnion, 1, [0xff, 0]), (DirectColumn, 1, [0xff, 0x54]), (NestedColumn, 1, [0xff, 0x0e]),
            (ScalarColumn, 1, [0xff]), (RootSibling, 1, [0xff])],
        [(0, 0), (0, 0), (0, 0), (0, 0), (0, 0), (0, 0), (0, 0), (0, 0)]);
}
