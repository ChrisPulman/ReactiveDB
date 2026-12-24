// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks table body boundaries and sparse worksheet cells.</summary>
public sealed class ExcelTableBoundsTests
{
    /// <summary>Table name used in the fixtures.</summary>
    private const string TableName = "Sensors";

    /// <summary>Number of table columns in the two-column fixture.</summary>
    private const int Two = 2;

    /// <summary>First single-column value.</summary>
    private const decimal First = 11M;

    /// <summary>Last single-column value.</summary>
    private const decimal Last = 12M;

    /// <summary>Middle-column sample value.</summary>
    private const decimal Three = 3M;

    /// <summary>Right-column sample value.</summary>
    private const decimal Four = 4M;

    /// <summary>Trailing-row sample value.</summary>
    private const decimal Five = 5M;

    /// <summary>Reads every row of a headerless single-column table using absolute bounds.</summary>
    /// <param name="typed">Whether to use the typed reader.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task HeaderlessSingleColumnAbsoluteBounds(bool typed)
    {
        const string table = "<table displayName='Sensors' ref='$D$3:$D$6' headerRowCount='0'>"
            + "<tableColumns count='1'><tableColumn name='Only'/></tableColumns></table>";
        const string rows = "<row r='3'><c r='C3'><v>99</v></c><c r='D3'><v>11</v></c></row>"
            + "<row r='5'/><row r='6'><c r='D6'><v>12</v></c><c r='E6'><v>99</v></c></row>";
        await using var metadataStream = ExcelTableFixture.Create(table: table, rows: rows);
        var tables = await ExcelWorkbook.ReadTablesAsync(metadataStream, CancellationToken.None);
        await Assert.That(tables.Count).IsEqualTo(1);
        await Assert.That(tables[0].Reference).IsEqualTo("$D$3:$D$6");
        await Assert.That(tables[0].HeaderRowCount).IsEqualTo(0);
        await Assert.That(tables[0].TotalsRowCount).IsEqualTo(0);
        await Assert.That(tables[0].Columns.Count).IsEqualTo(1);
        await Assert.That(tables[0].Columns[0]).IsEqualTo("Only");
        await using var source = ExcelTableFixture.Create(table: table, rows: rows);
        await AssertRowsAsync(source, typed, [[First], [null], [null], [Last]]);
    }

    /// <summary>A default header with optional totals may leave no body rows.</summary>
    /// <param name="typed">Whether to use the typed reader.</param>
    /// <param name="totals">Whether the last row is a totals row.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false, false)]
    [Arguments(false, true)]
    [Arguments(true, false)]
    [Arguments(true, true)]
    public async Task DefaultHeaderWithNoBody(bool typed, bool totals)
    {
        var reference = totals ? "B2:C3" : "B2:C2";
        var totalsAttribute = totals ? " totalsRowCount='1'" : string.Empty;
        var table = $"<table displayName='Sensors' ref='{reference}'{totalsAttribute}><tableColumns count='2'><tableColumn name='Id'/><tableColumn name='Value'/></tableColumns></table>";
        const string rows = "<row r='2'><c r='B2'><v>1</v></c><c r='C2'><v>2</v></c></row>"
            + "<row r='3'><c r='B3'><v>3</v></c><c r='C3'><v>4</v></c></row>";
        await using var metadataStream = ExcelTableFixture.Create(table: table, rows: rows);
        var tables = await ExcelWorkbook.ReadTablesAsync(metadataStream, CancellationToken.None);
        await Assert.That(tables.Count).IsEqualTo(1);
        await Assert.That(tables[0].HeaderRowCount).IsEqualTo(1);
        await Assert.That(tables[0].TotalsRowCount).IsEqualTo(totals ? 1 : 0);
        await Assert.That(tables[0].Columns.Count).IsEqualTo(Two);
        await using var source = ExcelTableFixture.Create(table: table, rows: rows);
        await AssertRowsAsync(source, typed, []);
    }

    /// <summary>Missing physical rows and missing cells occupy null positions within the body.</summary>
    /// <param name="typed">Whether to use the typed reader.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task SparseRectangularBody(bool typed)
    {
        const string table = "<table displayName='Sensors' ref='B2:D6'>"
            + "<tableColumns count='3'><tableColumn name='A'/><tableColumn name='B'/><tableColumn name='C'/></tableColumns></table>";
        const string rows = "<row r='2'><c r='B2'><v>99</v></c></row>"
            + "<row r='3'><c r='B3'><v>1</v></c><c r='D3'><v>4</v></c></row>"
            + "<row r='5'><c r='C5'><v>3</v></c></row>"
            + "<row r='6'><c r='D6'><v>5</v></c></row>"
            + "<row r='7'><c r='B7'><v>99</v></c></row>";
        object?[][] expected = [[1M, null, Four], [null, null, null], [null, Three, null], [null, null, Five]];
        await using var source = ExcelTableFixture.Create(table: table, rows: rows);
        await AssertRowsAsync(source, typed, expected);
    }

    /// <summary>Checks the full rectangular body and leaves the input open.</summary>
    /// <param name="source">Table fixture.</param>
    /// <param name="typed">Whether to use typed values.</param>
    /// <param name="expected">Expected row and column positions.</param>
    /// <returns>Verification completion.</returns>
    private static async Task AssertRowsAsync(Stream source, bool typed, object?[][] expected)
    {
        var query = typed
            ? ExcelWorkbook.ReadTableTypedAsync(source, TableName, CancellationToken.None)
            : ExcelWorkbook.ReadTableAsync(source, TableName, CancellationToken.None);
        var actual = await query.ToArrayAsync();
        await Assert.That(actual.Length).IsEqualTo(expected.Length);
        for (var row = 0; row < expected.Length; row++)
        {
            await Assert.That(actual[row].Length).IsEqualTo(expected[row].Length);
            for (var column = 0; column < expected[row].Length; column++)
            {
                await Assert.That(actual[row][column]).IsEqualTo(expected[row][column]);
            }
        }

        await Assert.That(source.CanRead).IsTrue();
    }
}
