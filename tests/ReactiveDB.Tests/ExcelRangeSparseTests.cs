// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks sparse physical worksheet coordinates in rectangular ranges.</summary>
public sealed class ExcelRangeSparseTests
{
    /// <summary>Stored numeric value 2.</summary>
    private const decimal Two = 2M;

    /// <summary>Stored numeric value 3.</summary>
    private const decimal Three = 3M;

    /// <summary>Stored numeric value 4.</summary>
    private const decimal Four = 4M;

    /// <summary>Stored numeric value 5.</summary>
    private const decimal Five = 5M;

    /// <summary>Stored numeric value 33.</summary>
    private const decimal ThirdRowC = 33M;

    /// <summary>Stored numeric value 44.</summary>
    private const decimal ThirdRowD = 44M;

    /// <summary>Fills leading, middle and trailing missing rows and cells with nulls.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public Task SparseRowsAndCells()
    {
        const string xml = "<row r='2'><c r='B2'><v>2</v></c><c r='D2'><v>4</v></c></row>"
            + "<row><c><v>11</v></c><c r='C3'><v>33</v></c><c><v>44</v></c></row>"
            + "<row r='5'><c r='B5' t='b'><v>1</v></c><c r='D5'><v>5</v></c></row>";
        object?[][] expected =
        [
            [null, null, null],
            [Two, null, Four],
            [null, ThirdRowC, ThirdRowD],
            [null, null, null],
            [true, null, Five],
            [null, null, null],
            [null, null, null],
        ];
        return CheckAsync(xml, "B1:D7", expected);
    }

    /// <summary>Infers omitted first and later row coordinates and sequential cell references.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public Task ImplicitCoordinates()
    {
        const string xml = "<row><c><v>1</v></c><c><v>2</v></c></row>"
            + "<row r='3'><c r='C3'><v>3</v></c><c><v>4</v></c></row>"
            + "<row><c t='inlineStr'><is><t>last</t></is></c></row>";
        object?[][] expected =
        [
            [1M, Two, null, null],
            [null, null, null, null],
            [null, null, Three, Four],
            ["last", null, null, null],
        ];
        return CheckAsync(xml, "A1:D4", expected);
    }

    /// <summary>Checks every selected row and cell without losing coordinate positions.</summary>
    /// <param name="xml">Worksheet row elements.</param>
    /// <param name="range">Requested range.</param>
    /// <param name="expected">Expected rectangular values.</param>
    /// <returns>Assertion completion.</returns>
    private static async Task CheckAsync(string xml, string range, object?[][] expected)
    {
        await using var stream = ExcelRangeFixture.Create(xml);
        var actual = await ExcelWorkbook.ReadRangeAsync(stream, range, "Data", CancellationToken.None).ToArrayAsync();
        await Assert.That(actual.Length).IsEqualTo(expected.Length);
        for (var row = 0; row < expected.Length; row++)
        {
            await Assert.That(actual[row].Length).IsEqualTo(expected[row].Length);
            for (var column = 0; column < expected[row].Length; column++)
            {
                await Assert.That(actual[row][column]).IsEqualTo(expected[row][column]);
            }
        }

        await Assert.That(stream.CanRead).IsTrue();
    }
}
