// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace ReactiveDB.Tests;

/// <summary>Exercises the shape and name matching of projected ORC rows.</summary>
public sealed class OrcProjectionShapeTests
{
    /// <summary>ORC struct kind.</summary>
    private const int StructKind = 12;

    /// <summary>ORC integer kind.</summary>
    private const int IntegerKind = 3;

    /// <summary>Second child type identifier.</summary>
    private const int SecondChild = 2;

    /// <summary>Third child type identifier.</summary>
    private const int ThirdChild = 3;

    /// <summary>Number of rows in the projection fixture.</summary>
    private const int RowCount = 2;

    /// <summary>Returns requested fields in request order with case-sensitive names and matching values.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task ProjectionPreservesRequestedOrderAndCase()
    {
        const int upperFirst = 3;
        const int upperSecond = 4;
        const int lowerSecond = 2;
        await using var source = ThreeColumns();
        var rows = await OrcFile.ReadAsync(source, new OrcReadOptions { Columns = ["V", "v"] }, CancellationToken.None).ToArrayAsync();

        await Assert.That(rows.Length).IsEqualTo(RowCount);
        await Assert.That(rows[0].Keys.SequenceEqual(["V", "v"])).IsTrue();
        await Assert.That(rows[0]["V"]).IsEqualTo(upperFirst);
        await Assert.That(rows[0]["v"]).IsEqualTo(1);
        await Assert.That(rows[1]["V"]).IsEqualTo(upperSecond);
        await Assert.That(rows[1]["v"]).IsEqualTo(lowerSecond);
    }

    /// <summary>Returns one independent empty row for each source row.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task EmptyProjectionPreservesIndependentRows()
    {
        await using var source = ThreeColumns();
        var rows = await OrcFile.ReadAsync(source, new OrcReadOptions { Columns = [] }, CancellationToken.None).ToArrayAsync();

        await Assert.That(rows.Length).IsEqualTo(RowCount);
        await Assert.That(rows[0].Count).IsEqualTo(0);
        await Assert.That(rows[1].Count).IsEqualTo(0);
        await Assert.That(ReferenceEquals(rows[0], rows[1])).IsFalse();
    }

    /// <summary>Treats a dot in a field name as a literal character.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task ProjectionMatchesLiteralDottedName()
    {
        const int first = 5;
        const int second = 6;
        await using var source = ThreeColumns();
        var rows = await OrcFile.ReadAsync(source, new OrcReadOptions { Columns = ["a.b"] }, CancellationToken.None).ToArrayAsync();

        await Assert.That(rows[0].Keys.SequenceEqual(["a.b"])).IsTrue();
        await Assert.That(rows[0]["a.b"]).IsEqualTo(first);
        await Assert.That(rows[1]["a.b"]).IsEqualTo(second);
    }

    /// <summary>Rejects duplicate source names even when the ambiguous field is not selected.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task ProjectionRejectsDuplicateSourceNames()
    {
        await using var source = OrcFixture.Create(
            1,
            [(StructKind, [1, SecondChild, ThirdChild], ["v", "duplicate", "duplicate"]), (IntegerKind, [], []), (IntegerKind, [], []), (IntegerKind, [], [])],
            [(1, 1, Convert.FromHexString("FF02")), (SecondChild, 1, Convert.FromHexString("FF04")), (ThirdChild, 1, Convert.FromHexString("FF06"))],
            [(0, 0), (0, 0), (0, 0), (0, 0)]);
        await Assert.That(async () => await OrcFile.ReadAsync(source, new OrcReadOptions { Columns = ["v"] }, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
    }

    /// <summary>Creates two rows with three distinct integer fields.</summary>
    /// <returns>Fixture stream positioned at the beginning.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static MemoryStream ThreeColumns() => OrcFixture.Create(
        RowCount,
        [(StructKind, [1, SecondChild, ThirdChild], ["v", "V", "a.b"]), (IntegerKind, [], []), (IntegerKind, [], []), (IntegerKind, [], [])],
        [(1, 1, Convert.FromHexString("FE0204")), (SecondChild, 1, Convert.FromHexString("FE0608")), (ThirdChild, 1, Convert.FromHexString("FE0A0C"))],
        [(0, 0), (0, 0), (0, 0), (0, 0)]);
}
