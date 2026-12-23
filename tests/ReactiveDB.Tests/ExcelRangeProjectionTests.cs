// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks that range projection decodes only selected worksheet cells.</summary>
public sealed class ExcelRangeProjectionTests
{
    /// <summary>Expected selected value.</summary>
    private const decimal ExpectedNumber = 7M;

    /// <summary>Number of columns in the selected rectangle.</summary>
    private const int Width = 2;

    /// <summary>One-row rectangle excluding invalid cached values on both sides.</summary>
    private const string Selection = "B2:C2";

    /// <summary>Worksheet with invalid payloads around a valid projected cell.</summary>
    private const string Sheet = "<row r='1'><c r='A1' t='b'><v>2</v></c></row>"
        + "<metadata><row r='999'/></metadata>"
        + "<row r='2'><c r='A2' t='b'><v>2</v></c><ignored>not a cell</ignored>"
        + "<c r='B2'><v>7</v></c><c r='D2' t='s'><v>999</v></c></row>"
        + "<row r='3'><c r='A3'><v>1E9999</v></c></row>";

    /// <summary>Skips invalid values outside the rectangle and ignores unrelated XML elements.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SkipsUnselectedPayloads()
    {
        await using var stream = ExcelRangeFixture.Create(Sheet);
        var rows = await ExcelWorkbook.ReadRangeAsync(stream, Selection).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(rows[0].Length).IsEqualTo(Width);
        await Assert.That(rows[0][0]).IsEqualTo(ExpectedNumber);
        await Assert.That(rows[0][1]).IsNull();
        await Assert.That(stream.CanRead).IsTrue();
    }

    /// <summary>Rejects those same invalid payloads when the range selects them.</summary>
    /// <param name="range">Invalid cell to select.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("A2")]
    [Arguments("D2")]
    public async Task SelectedInvalidPayloadFails(string range)
    {
        await using var stream = ExcelRangeFixture.Create(Sheet);
        await Assert.That(async () => await ExcelWorkbook.ReadRangeAsync(stream, range).ToArrayAsync()).Throws<InvalidDataException>();
        await Assert.That(stream.CanRead).IsTrue();
    }

    /// <summary>Stops at the last selected row before validating a malformed later row.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DoesNotVisitLaterInvalidRow()
    {
        const string sheet = "<row r='2'><c r='B2'><v>7</v></c></row>"
            + "<row r='0'><c r='A0' t='b'><v>2</v></c></row>";
        await using var stream = ExcelRangeFixture.Create(sheet);
        var rows = await ExcelWorkbook.ReadRangeAsync(stream, Selection).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(rows[0][0]).IsEqualTo(ExpectedNumber);
        await Assert.That(rows[0][1]).IsNull();
    }
}
