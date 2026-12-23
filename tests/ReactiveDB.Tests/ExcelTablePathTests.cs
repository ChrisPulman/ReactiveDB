// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks safe table relationship target resolution.</summary>
public sealed class ExcelTablePathTests
{
    /// <summary>Spreadsheet table relationship type.</summary>
    private const string TableType = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/table";

    /// <summary>Name of the fixture table.</summary>
    private const string TableName = "Sensors";

    /// <summary>Number of data rows.</summary>
    private const int RowCount = 2;

    /// <summary>First data value.</summary>
    private const decimal FirstValue = 10M;

    /// <summary>Second data value.</summary>
    private const decimal SecondValue = 20M;

    /// <summary>Resolves equivalent relative and absolute targets with dot segments.</summary>
    /// <param name="target">Table relationship target.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("../tables/tab.xml")]
    [Arguments("/xl/tables/tab.xml")]
    [Arguments("./../tables/tab.xml")]
    [Arguments("../tables/./tab.xml")]
    [Arguments("../tables/sub/../tab.xml")]
    [Arguments("/xl/tables/sub/../tab.xml")]
    public async Task ValidTargetsResolveToSameTable(string target)
    {
        await using var stream = ExcelTableFixture.Create(relationships: Relationship(target));
        var tables = await ExcelWorkbook.ReadTablesAsync(stream, CancellationToken.None);
        await Assert.That(tables.Count).IsEqualTo(1);
        await Assert.That(tables[0].Name).IsEqualTo(TableName);
        stream.Position = 0;
        var rows = await ExcelWorkbook.ReadTableAsync(stream, TableName, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(RowCount);
        await Assert.That(rows[0][1]).IsEqualTo(FirstValue);
        await Assert.That(rows[1][1]).IsEqualTo(SecondValue);
        await Assert.That(stream.CanRead).IsTrue();
    }

    /// <summary>Rejects URI syntax, root escapes, empty segments and paths resolving only to root.</summary>
    /// <param name="target">Invalid relationship target.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("")]
    [Arguments("https://example.invalid/table.xml")]
    [Arguments("../tables/&#x9;tab.xml")]
    [Arguments("file:../tables/tab.xml")]
    [Arguments("C:/xl/tables/tab.xml")]
    [Arguments("../tables/tab.xml?x=1")]
    [Arguments("../tables/tab.xml#section")]
    [Arguments("../tables/%74ab.xml")]
    [Arguments("..\\tables\\tab.xml")]
    [Arguments("../../../xl/tables/tab.xml")]
    [Arguments("/../xl/tables/tab.xml")]
    [Arguments("../tables//tab.xml")]
    [Arguments("//xl/tables/tab.xml")]
    [Arguments("../tables/tab.xml/")]
    [Arguments("../..")]
    [Arguments("/")]
    [Arguments("/.")]
    public async Task InvalidTargetsAreRejected(string target)
    {
        await using var stream = ExcelTableFixture.Create(relationships: Relationship(target));
        await Assert.That(async () => await ExcelWorkbook.ReadTablesAsync(stream, CancellationToken.None)).Throws<InvalidDataException>();
        await Assert.That(stream.CanRead).IsTrue();
    }

    /// <summary>Builds one relationship entry with the specified target.</summary>
    /// <param name="target">Relationship target.</param>
    /// <returns>Relationship XML.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static string Relationship(string target) => $"<Relationship Id='r1' Type='{TableType}' Target='{target}'/>";
}
