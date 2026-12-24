// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks structured table discovery and data reading.</summary>
public sealed class ExcelTableReadTests
{
    /// <summary>Expected count of selected data rows and columns.</summary>
    private const int PairCount = 2;

    /// <summary>First measurement.</summary>
    private const decimal FirstValue = 10M;

    /// <summary>Second measurement.</summary>
    private const decimal SecondValue = 20M;

    /// <summary>Discovers the table's original range and header and totals settings.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task DiscoversTableMetadata()
    {
        await using var stream = ExcelTableFixture.Create();
        var tables = await ExcelWorkbook.ReadTablesAsync(stream, CancellationToken.None);
        await Assert.That(tables.Count).IsEqualTo(1);
        var table = tables[0];
        await Assert.That(table.Name).IsEqualTo("Sensors");
        await Assert.That(table.SheetName).IsEqualTo("Data");
        await Assert.That(table.Reference).IsEqualTo("B2:C5");
        await Assert.That(table.HeaderRowCount).IsEqualTo(1);
        await Assert.That(table.TotalsRowCount).IsEqualTo(1);
        await Assert.That(table.Columns).IsEquivalentTo(["Id", "Value"], TUnit.Assertions.Enums.CollectionOrdering.Matching);
        await Assert.That(stream.CanRead).IsTrue();
    }

    /// <summary>Reads case-insensitive names without returning header or totals rows.</summary>
    /// <param name="typed">Whether to use typed cell reading.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task ReadsOnlyDataRows(bool typed)
    {
        await using var stream = ExcelTableFixture.Create();
        var rows = await (typed
            ? ExcelWorkbook.ReadTableTypedAsync(stream, "sEnSoRs", CancellationToken.None)
            : ExcelWorkbook.ReadTableAsync(stream, "sEnSoRs", CancellationToken.None)).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(PairCount);
        await Assert.That(rows[0].Length).IsEqualTo(PairCount);
        await Assert.That(rows[1].Length).IsEqualTo(PairCount);
        await Assert.That(rows[0][0]).IsEqualTo(1M);
        await Assert.That(rows[0][1]).IsEqualTo(FirstValue);
        await Assert.That(rows[1][0]).IsEqualTo((decimal)PairCount);
        await Assert.That(rows[1][1]).IsEqualTo(SecondValue);
        await Assert.That(stream.CanRead).IsTrue();
    }

    /// <summary>Unknown names fail during enumeration without closing the workbook.</summary>
    /// <param name="typed">Whether to use typed cell reading.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task MissingTableFails(bool typed)
    {
        await using var stream = ExcelTableFixture.Create();
        var rows = typed
            ? ExcelWorkbook.ReadTableTypedAsync(stream, "missing", CancellationToken.None)
            : ExcelWorkbook.ReadTableAsync(stream, "missing", CancellationToken.None);
        await Assert.That(async () => await rows.ToArrayAsync()).Throws<KeyNotFoundException>();
        await Assert.That(stream.CanRead).IsTrue();
    }

    /// <summary>A worksheet without table parts has no discovered tables.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task NoTablePartsReturnsEmpty()
    {
        await using var stream = ExcelTableFixture.Create(parts: string.Empty);
        var tables = await ExcelWorkbook.ReadTablesAsync(stream, CancellationToken.None);
        await Assert.That(tables.Count).IsEqualTo(0);
        await Assert.That(stream.CanRead).IsTrue();
    }

    /// <summary>Stopping enumeration early leaves the caller-owned stream usable.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task EarlyDisposalLeavesStreamOpen()
    {
        await using var stream = ExcelTableFixture.Create();
        await using (var rows = ExcelWorkbook.ReadTableAsync(stream, "Sensors", CancellationToken.None).GetAsyncEnumerator())
        {
            await Assert.That(await rows.MoveNextAsync()).IsTrue();
            await Assert.That(rows.Current[0]).IsEqualTo(1M);
        }

        await Assert.That(stream.CanRead).IsTrue();
        stream.Position = 0;
        var tables = await ExcelWorkbook.ReadTablesAsync(stream, CancellationToken.None);
        await Assert.That(tables.Count).IsEqualTo(1);
        await Assert.That(stream.CanRead).IsTrue();
    }
}
