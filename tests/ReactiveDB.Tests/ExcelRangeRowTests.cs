// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks worksheet row coordinates during bounded range reading.</summary>
public sealed class ExcelRangeRowTests
{
    /// <summary>Range including the small row coordinates used by malformed fixtures.</summary>
    private const string SmallRange = "A1:A4";

    /// <summary>Rejects invalid, duplicated and decreasing row coordinates encountered in the selected region.</summary>
    /// <param name="sheetData">Raw worksheet row elements.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("<row r='0'/>")]
    [Arguments("<row r='-1'/>")]
    [Arguments("<row r='not-a-number'/>")]
    [Arguments("<row r='999999999999999999999999'/>")]
    [Arguments("<row r='2'/><row r='2'/>")]
    [Arguments("<row r='3'/><row r='1'/>")]
    [Arguments("<row/><row r='1'/>")]
    [Arguments("<row r='2'/><row/><row r='3'/>")]
    public async Task InvalidCoordinates_ThrowAndLeaveStreamOpen(string sheetData)
    {
        await using var stream = ExcelRangeFixture.Create(sheetData);
        await Assert.That(async () => await ExcelWorkbook.ReadRangeAsync(stream, SmallRange, null, CancellationToken.None).ToArrayAsync())
            .Throws<InvalidDataException>();
        await Assert.That(stream.CanRead).IsTrue();
    }

    /// <summary>Rejects an explicit coordinate beyond the last legal worksheet row.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task AboveMaximumRow_IsInvalid()
    {
        await using var stream = ExcelRangeFixture.Create("<row r='1048577'/>");
        await Assert.That(async () => await ExcelWorkbook.ReadRangeAsync(stream, "A1048576", null, CancellationToken.None).ToArrayAsync())
            .Throws<InvalidDataException>();
        await Assert.That(stream.CanRead).IsTrue();
    }

    /// <summary>Implicit coordinates follow the previous physical row and leave sparse rows null.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ImplicitRows_AdvanceAfterExplicitCoordinate()
    {
        await using var stream = ExcelRangeFixture.Create("<row r='2'/><row/><row r='5'/>");
        var rows = await ExcelWorkbook.ReadRangeAsync(stream, "A1:A5", null, CancellationToken.None).ToArrayAsync();
        const int expectedCount = 5;
        await Assert.That(rows.Length).IsEqualTo(expectedCount);
        foreach (var row in rows)
        {
            await Assert.That(row.Length).IsEqualTo(1);
            await Assert.That(row[0]).IsNull();
        }
    }

    /// <summary>Reading stops at the maximum selected row without advancing to a later implicit row.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task MaximumSelectedRow_DoesNotReadFollowingImplicitRow()
    {
        await using var stream = ExcelRangeFixture.Create("<row r='1048576'/><row/>");
        var row = await ExcelWorkbook.ReadRangeAsync(stream, "A1048576", null, CancellationToken.None).SingleAsync();
        await Assert.That(row.Length).IsEqualTo(1);
        await Assert.That(row[0]).IsNull();
        await Assert.That(stream.CanRead).IsTrue();
    }
}
