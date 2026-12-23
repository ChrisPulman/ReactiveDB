// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks cell reference validation while reading worksheet ranges.</summary>
public sealed class ExcelRangeCellTests
{
    /// <summary>Range containing the fixture's first two worksheet rows.</summary>
    private const string Range = "A1:B2";

    /// <summary>Rejects malformed, out-of-bounds and overflowing references.</summary>
    /// <param name="reference">Invalid worksheet cell reference.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("A0")]
    [Arguments("A01")]
    [Arguments("A1048577")]
    [Arguments("XFE1")]
    [Arguments("1")]
    [Arguments("A")]
    [Arguments("A-1")]
    [Arguments("A1x")]
    [Arguments("ZZZZZZZZZZZZZZZZZZZZ1")]
    public async Task RejectsMalformedCellReferences(string reference)
    {
        await using var stream = ExcelRangeFixture.Create($"<row r='1'><c r='{reference}'/></row>");
        await Assert.That(async () => await ExcelWorkbook.ReadRangeAsync(stream, Range, CancellationToken.None).ToArrayAsync())
            .Throws<InvalidDataException>();
        await Assert.That(stream.CanRead).IsTrue();
    }

    /// <summary>Rejects repeated and descending cells, including cells outside the selected columns.</summary>
    /// <param name="cells">Cell XML within the first worksheet row.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("<c r='A1'/><c r='A1'/>")]
    [Arguments("<c r='C1'/><c r='B1'/>")]
    [Arguments("<c/><c r='A1'/>")]
    [Arguments("<c r='B1'/><c/><c r='C1'/>")]
    [Arguments("<c r='XFD1'/><c/>")]
    public async Task RejectsInvalidCellOrder(string cells)
    {
        await using var stream = ExcelRangeFixture.Create($"<row r='1'>{cells}</row>");
        await Assert.That(async () => await ExcelWorkbook.ReadRangeAsync(stream, Range, CancellationToken.None).ToArrayAsync())
            .Throws<InvalidDataException>();
        await Assert.That(stream.CanRead).IsTrue();
    }

    /// <summary>Rejects cells whose row number does not match the explicit or inferred owning row.</summary>
    /// <param name="rows">Worksheet rows containing a mismatched cell reference.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("<row r='2'><c r='A1'/></row>")]
    [Arguments("<row r='2'><c r='A3'/></row>")]
    [Arguments("<row r='1'/><row><c r='A1'/></row>")]
    public async Task RejectsCellRowMismatch(string rows)
    {
        await using var stream = ExcelRangeFixture.Create(rows);
        await Assert.That(async () => await ExcelWorkbook.ReadRangeAsync(stream, Range, CancellationToken.None).ToArrayAsync())
            .Throws<InvalidDataException>();
        await Assert.That(stream.CanRead).IsTrue();
    }

    /// <summary>Reads valid explicit and implicit adjacent cells in their proper range positions.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ExplicitThenImplicitCell()
    {
        const decimal first = 12M;
        const decimal second = 13M;
        await using var stream = ExcelRangeFixture.Create("<row r='2'><c r='B2'><v>12</v></c><c><v>13</v></c></row>");
        var rows = await ExcelWorkbook.ReadRangeAsync(stream, "A2:D2", CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(1);
        object?[] expected = [null, first, second, null];
        await Assert.That(rows[0]).IsEquivalentTo(expected, TUnit.Assertions.Enums.CollectionOrdering.Matching);
        await Assert.That(stream.CanRead).IsTrue();
    }
}
