// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks malformed workbook styles in typed Excel reads.</summary>
public sealed class ExcelTemporalStyleTests
{
    /// <summary>Single numeric cell using the first style.</summary>
    private const string NumericCell = "<c r='A1' s='0'><v>42</v></c>";

    /// <summary>Checks malformed and out-of-range cell style indices.</summary>
    /// <param name="index">Raw style index attribute.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("")]
    [Arguments("-1")]
    [Arguments("not-a-number")]
    [Arguments("1.5")]
    [Arguments("2147483648")]
    [Arguments("1")]
    public async Task InvalidCellStyleIndex_IsRejected(string index)
    {
        await using var stream = ExcelTemporalFixture.Open($"<c r='A1' s='{index}'><v>42</v></c>", ExcelTemporalFixture.Styles(0));
        await Assert.That(async () => await ExcelWorkbook.ReadTypedAsync(stream, CancellationToken.None).ToArrayAsync()).Throws<InvalidDataException>();
        await Assert.That(stream.CanRead).IsTrue();
    }

    /// <summary>Rejects malformed number-format identifiers on cell style entries.</summary>
    /// <param name="id">Raw number-format identifier.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("")]
    [Arguments("-1")]
    [Arguments("invalid")]
    [Arguments("1.5")]
    [Arguments("2147483648")]
    public async Task InvalidCellFormatId_IsRejected(string id)
    {
        var styles = $"<cellXfs><xf numFmtId='{id}'/></cellXfs>";
        await using var stream = ExcelTemporalFixture.Open(NumericCell, styles);
        await Assert.That(async () => await ExcelWorkbook.ReadTypedAsync(stream, CancellationToken.None).ToArrayAsync()).Throws<InvalidDataException>();
    }

    /// <summary>Rejects malformed custom format declarations and duplicate custom IDs.</summary>
    /// <param name="formats">Raw custom format declarations.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("<numFmt numFmtId='164'/>")]
    [Arguments("<numFmt formatCode='yyyy'/>")]
    [Arguments("<numFmt numFmtId='-1' formatCode='yyyy'/>")]
    [Arguments("<numFmt numFmtId='bad' formatCode='yyyy'/>")]
    [Arguments("<numFmt numFmtId='164' formatCode='yyyy'/><numFmt numFmtId='164' formatCode='mm'/>")]
    public async Task InvalidCustomFormat_IsRejected(string formats)
    {
        var styles = $"<numFmts>{formats}</numFmts><cellXfs><xf numFmtId='164'/></cellXfs>";
        await using var stream = ExcelTemporalFixture.Open(NumericCell, styles);
        await Assert.That(async () => await ExcelWorkbook.ReadTypedAsync(stream, CancellationToken.None).ToArrayAsync()).Throws<InvalidDataException>();
    }

    /// <summary>Without a styles part, omitted or explicit style zero remains a numeric value.</summary>
    /// <param name="cell">Numeric worksheet cell.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("<c r='A1'><v>42</v></c>")]
    [Arguments(NumericCell)]
    public async Task MissingStyles_DefaultStyleIsNumeric(string cell)
    {
        const decimal expected = 42M;
        await using var stream = ExcelTemporalFixture.Open(cell);
        var row = await ExcelWorkbook.ReadTypedAsync(stream, CancellationToken.None).SingleAsync();
        await Assert.That(row[0]).IsEqualTo(expected);
        await Assert.That(stream.CanRead).IsTrue();
    }

    /// <summary>A nonzero style is invalid when no styles part exists.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task MissingStyles_NonzeroIndexIsRejected()
    {
        await using var stream = ExcelTemporalFixture.Open("<c r='A1' s='1'><v>42</v></c>");
        await Assert.That(async () => await ExcelWorkbook.ReadTypedAsync(stream, CancellationToken.None).ToArrayAsync()).Throws<InvalidDataException>();
        await Assert.That(stream.CanRead).IsTrue();
    }

    /// <summary>An empty stylesheet uses the default numeric style.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task EmptyStyleSheet()
    {
        const decimal expected = 42M;
        await using var stream = ExcelTemporalFixture.Open(NumericCell, "<cellXfs/>");
        var row = await ExcelWorkbook.ReadTypedAsync(stream).SingleAsync();
        await Assert.That(row[0]).IsEqualTo(expected);
    }

    /// <summary>An absent number-format attribute defaults to numeric format zero.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task MissingFormatId_DefaultsToNumeric()
    {
        const decimal expected = 42M;
        await using var stream = ExcelTemporalFixture.Open(NumericCell, "<cellXfs><xf/></cellXfs>");
        var row = await ExcelWorkbook.ReadTypedAsync(stream, CancellationToken.None).SingleAsync();
        await Assert.That(row[0]).IsEqualTo(expected);
    }

    /// <summary>An unrecognized custom format identifier falls back to a number.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task UndefinedCustomFormat_FallsBackToNumeric()
    {
        const decimal expected = 42M;
        await using var stream = ExcelTemporalFixture.Open(NumericCell, "<cellXfs><xf numFmtId='164'/></cellXfs>");
        var row = await ExcelWorkbook.ReadTypedAsync(stream, CancellationToken.None).SingleAsync();
        await Assert.That(row[0]).IsEqualTo(expected);
    }
}
