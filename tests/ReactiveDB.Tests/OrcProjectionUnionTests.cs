// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exercises projection of ORC union values.</summary>
public sealed class OrcProjectionUnionTests
{
    /// <summary>FirstChild in the fixture.</summary>
    private const int FirstChild = 2;

    /// <summary>ORC struct type.</summary>
    private const int StructKind = 12;

    /// <summary>ORC union type.</summary>
    private const int UnionKind = 13;

    /// <summary>ORC integer type.</summary>
    private const int IntKind = 3;

    /// <summary>Second union child column.</summary>
    private const int SecondChild = 3;

    /// <summary>Unselected sibling column.</summary>
    private const int OmittedColumn = 4;

    /// <summary>Number of rows in the fixture.</summary>
    private const int RowCount = 3;

    /// <summary>First value of the first variant.</summary>
    private const int FirstValue = 7;

    /// <summary>Value of the second variant.</summary>
    private const int SecondValue = 42;

    /// <summary>Second value of the first variant.</summary>
    private const int ThirdValue = 9;

    /// <summary>Reads union tags and both children while skipping a corrupt sibling.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task ProjectsUnionAndSkipsCorruptSibling()
    {
        await using var source = CreateFixture();
        var rows = await OrcFile.ReadAsync(source, new OrcReadOptions { Columns = ["v"] }, CancellationToken.None).ToArrayAsync();

        await Assert.That(rows.Length).IsEqualTo(RowCount);
        await Assert.That(rows[0].Count).IsEqualTo(1);
        await Assert.That(rows[0]["v"]).IsEqualTo(new OrcUnion(0, FirstValue));
        await Assert.That(rows[1]["v"]).IsEqualTo(new OrcUnion(1, SecondValue));
        await Assert.That(rows[2]["v"]).IsEqualTo(new OrcUnion(0, ThirdValue));

        await using var fullSource = CreateFixture();
        await Assert.That(async () => await OrcFile.ReadAsync(fullSource, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
    }

    /// <summary>Creates alternating union tags and a truncated sibling integer stream.</summary>
    /// <returns>A readable ORC fixture.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static MemoryStream CreateFixture() => OrcFixture.Create(
        RowCount,
        [(StructKind, [1, OmittedColumn], ["v", "broken"]), (UnionKind, [FirstChild, SecondChild], []), (IntKind, [], []), (IntKind, [], []), (IntKind, [], [])],
        [(1, 1, [0xfd, 0x00, 0x01, 0x00]), (FirstChild, 1, [0xfe, 0x0e, 0x12]), (SecondChild, 1, [0xff, 0x54]), (OmittedColumn, 1, [0xff])],
        [(0, 0), (0, 0), (0, 0), (0, 0), (0, 0)]);
}
