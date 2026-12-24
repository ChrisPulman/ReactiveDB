// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks typed structured-table reads and selective cell decoding.</summary>
public sealed class ExcelTableTypedTests
{
    /// <summary>Table metadata with six columns and header and total rows.</summary>
    private const string Table = """
        <table displayName="Sensors" ref="B2:G5" totalsRowCount="1">
        <tableColumns count="6"><tableColumn name="Id"/><tableColumn name="Date"/><tableColumn name="Clock"/>
        <tableColumn name="Elapsed"/><tableColumn name="Stamp"/><tableColumn name="Text"/></tableColumns></table>
        """;

    /// <summary>Built-in numeric, date, clock, elapsed and timestamp styles.</summary>
    private const string Styles = """
        <styleSheet><cellXfs count="5"><xf numFmtId="0"/><xf numFmtId="14"/><xf numFmtId="21"/>
        <xf numFmtId="46"/><xf numFmtId="22"/></cellXfs></styleSheet>
        """;

    /// <summary>One shared string value.</summary>
    private const string SharedStrings = "<sst><si><t>shared</t></si></sst>";

    /// <summary>Rows with malformed cells outside the selected table data.</summary>
    private const string Rows = """
        <row r="2"><c r="B2" s="999"><v>bad</v></c></row>
        <row r="3"><c r="A3" t="s"><v>999</v></c><c r="B3"><v>1</v></c>
        <c r="C3" s="1"><v>61</v></c><c r="D3" s="2"><v>0.5</v></c><c r="E3" s="3"><v>1.5</v></c>
        <c r="F3" s="4"><v>61.5</v></c><c r="G3" t="inlineStr"><is><t>inline</t></is></c><c r="H3" s="999"><v>bad</v></c></row>
        <row r="4"><c r="B4"><v>2</v></c><c r="C4" s="1"><v>62</v></c><c r="D4" s="2"><v>0.25</v></c>
        <c r="E4" s="3"><v>2</v></c><c r="F4" s="4"><v>62.25</v></c><c r="G4" t="s"><v>0</v></c></row>
        <row r="5"><c r="B5" s="999"><v>bad</v></c></row>
        """;

    /// <summary>Number of data rows.</summary>
    private const int RowCount = 2;

    /// <summary>Number of selected table columns.</summary>
    private const int Width = 6;

    /// <summary>Index of the clock column.</summary>
    private const int ClockIndex = 2;

    /// <summary>Index of the elapsed column.</summary>
    private const int ElapsedIndex = 3;

    /// <summary>Index of the timestamp column.</summary>
    private const int TimestampIndex = 4;

    /// <summary>Index of the text column.</summary>
    private const int TextIndex = 5;

    /// <summary>Table name in declared casing.</summary>
    private const string TableName = "Sensors";

    /// <summary>Table name in alternate casing.</summary>
    private const string AlternateName = "sensors";

    /// <summary>Reads only the table data and applies temporal styles only in typed mode.</summary>
    /// <param name="typed">Whether to request logical temporal values.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task SelectedDataAndStyles(bool typed)
    {
        await using var stream = ExcelTableFixture.Create(table: Table, rows: Rows, styles: Styles, sharedStrings: SharedStrings);
        var source = typed
            ? ExcelWorkbook.ReadTableTypedAsync(stream, AlternateName, CancellationToken.None)
            : ExcelWorkbook.ReadTableAsync(stream, AlternateName, CancellationToken.None);
        var rows = await source.ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(RowCount);
        await Assert.That(rows[0].Length).IsEqualTo(Width);
        await Assert.That(rows[1].Length).IsEqualTo(Width);
        await Assert.That(rows[0][0]).IsEqualTo(1M);
        await Assert.That(rows[1][0]).IsEqualTo((decimal)RowCount);
        await Assert.That(rows[0][TextIndex]).IsEqualTo("inline");
        await Assert.That(rows[1][TextIndex]).IsEqualTo("shared");
        await CheckTemporalAsync(rows, typed);
        await Assert.That(stream.CanRead).IsTrue();
    }

    /// <summary>A malformed selected temporal serial fails typed reads but remains numeric in plain reads.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task InvalidSelectedDateIsDecoded()
    {
        const string rows = "<row r='3'><c r='B3' s='1'><v>60</v></c><c r='C3'><v>1</v></c></row>";
        await using var plain = ExcelTableFixture.Create(rows: rows, styles: Styles);
        var values = await ExcelWorkbook.ReadTableAsync(plain, TableName, CancellationToken.None).ToArrayAsync();
        const decimal invalidDate = 60M;
        await Assert.That(values[0][0]).IsEqualTo(invalidDate);
        await using var typed = ExcelTableFixture.Create(rows: rows, styles: Styles);
        await Assert.That(async () => await ExcelWorkbook.ReadTableTypedAsync(typed, TableName, CancellationToken.None).ToArrayAsync())
            .Throws<InvalidDataException>();
    }

    /// <summary>Checks the selected serial values or their corresponding temporal values.</summary>
    /// <param name="rows">Table data rows.</param>
    /// <param name="typed">Whether logical temporal conversion is enabled.</param>
    /// <returns>Assertion completion.</returns>
    private static async Task CheckTemporalAsync(object?[][] rows, bool typed)
    {
        const int year = 1900;
        const int march = 3;
        const int noon = 12;
        const int morning = 6;
        const int firstHours = 36;
        const int secondHours = 48;
        const decimal firstDateSerial = 61M;
        const decimal secondDateSerial = 62M;
        const decimal firstClockSerial = 0.5M;
        const decimal secondClockSerial = 0.25M;
        const decimal firstElapsedSerial = 1.5M;
        const decimal secondElapsedSerial = 2M;
        const decimal firstTimestampSerial = 61.5M;
        const decimal secondTimestampSerial = 62.25M;
        object firstDate = typed ? new DateOnly(year, march, 1) : firstDateSerial;
        object secondDate = typed ? new DateOnly(year, march, RowCount) : secondDateSerial;
        object firstClock = typed ? new TimeOnly(noon, 0) : firstClockSerial;
        object secondClock = typed ? new TimeOnly(morning, 0) : secondClockSerial;
        object firstElapsed = typed ? TimeSpan.FromHours(firstHours) : firstElapsedSerial;
        object secondElapsed = typed ? TimeSpan.FromHours(secondHours) : secondElapsedSerial;
        object firstTimestamp = typed ? new DateTime(year, march, 1, noon, 0, 0, DateTimeKind.Unspecified) : firstTimestampSerial;
        object secondTimestamp = typed ? new DateTime(year, march, RowCount, morning, 0, 0, DateTimeKind.Unspecified) : secondTimestampSerial;
        await Assert.That(rows[0][1]).IsEqualTo(firstDate);
        await Assert.That(rows[1][1]).IsEqualTo(secondDate);
        await Assert.That(rows[0][ClockIndex]).IsEqualTo(firstClock);
        await Assert.That(rows[1][ClockIndex]).IsEqualTo(secondClock);
        await Assert.That(rows[0][ElapsedIndex]).IsEqualTo(firstElapsed);
        await Assert.That(rows[1][ElapsedIndex]).IsEqualTo(secondElapsed);
        await Assert.That(rows[0][TimestampIndex]).IsEqualTo(firstTimestamp);
        await Assert.That(rows[1][TimestampIndex]).IsEqualTo(secondTimestamp);
    }
}
