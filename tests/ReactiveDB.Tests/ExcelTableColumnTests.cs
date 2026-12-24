// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks structured table column metadata and namespace boundaries.</summary>
public sealed class ExcelTableColumnTests
{
    /// <summary>Display name of the fixture table.</summary>
    private const string TableName = "Sensors";

    /// <summary>Number of columns in the valid two-column reference.</summary>
    private const int ColumnCount = 2;

    /// <summary>Rejects missing or repeated column containers, invalid counts, wrong width and invalid names.</summary>
    /// <param name="table">Complete table XML.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("<table displayName='Sensors' ref='B2:C5'/>")]
    [Arguments("<table displayName='Sensors' ref='B2:C5'><tableColumns><tableColumn name='Id'/><tableColumn name='Value'/></tableColumns><tableColumns/></table>")]
    [Arguments("<table displayName='Sensors' ref='B2:C5'><tableColumns count='bad'><tableColumn name='Id'/><tableColumn name='Value'/></tableColumns></table>")]
    [Arguments("<table displayName='Sensors' ref='B2:C5'><tableColumns count='-1'><tableColumn name='Id'/><tableColumn name='Value'/></tableColumns></table>")]
    [Arguments("<table displayName='Sensors' ref='B2:C5'><tableColumns count='2147483648'><tableColumn name='Id'/><tableColumn name='Value'/></tableColumns></table>")]
    [Arguments("<table displayName='Sensors' ref='B2:C5'><tableColumns count='1'><tableColumn name='Id'/><tableColumn name='Value'/></tableColumns></table>")]
    [Arguments("<table displayName='Sensors' ref='B2:C5'><tableColumns><tableColumn name='Id'/></tableColumns></table>")]
    [Arguments("<table displayName='Sensors' ref='B2:C5'><tableColumns><tableColumn name='Id'/><tableColumn name='Value'/><tableColumn name='Extra'/></tableColumns></table>")]
    [Arguments("<table displayName='Sensors' ref='B2:C5'><tableColumns><tableColumn/><tableColumn name='Value'/></tableColumns></table>")]
    [Arguments("<table displayName='Sensors' ref='B2:C5'><tableColumns><tableColumn name=''/><tableColumn name='Value'/></tableColumns></table>")]
    [Arguments("<table displayName='Sensors' ref='B2:C5'><tableColumns><tableColumn name='  '/><tableColumn name='Value'/></tableColumns></table>")]
    [Arguments("<table displayName='Sensors' ref='B2:C5'><tableColumns><tableColumn name='Id'/><tableColumn name='ID'/></tableColumns></table>")]
    public async Task RejectsInvalidColumns(string table)
    {
        await using var discovery = ExcelTableFixture.Create(table: table);
        await Assert.That(async () => await ExcelWorkbook.ReadTablesAsync(discovery, CancellationToken.None)).Throws<InvalidDataException>();
        await using var rows = ExcelTableFixture.Create(table: table);
        await Assert.That(async () => await ExcelWorkbook.ReadTableAsync(rows, TableName, CancellationToken.None).ToArrayAsync())
            .Throws<InvalidDataException>();
        await using var typed = ExcelTableFixture.Create(table: table);
        await Assert.That(async () => await ExcelWorkbook.ReadTableTypedAsync(typed, TableName, CancellationToken.None).ToArrayAsync())
            .Throws<InvalidDataException>();
    }

    /// <summary>Foreign-namespace column containers and column elements cannot satisfy required metadata.</summary>
    /// <param name="table">Table XML containing only partial real column metadata.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("<table xmlns:d='urn:decoy' displayName='Sensors' ref='B2:C5'><d:tableColumns><d:tableColumn name='Id'/><d:tableColumn name='Value'/></d:tableColumns></table>")]
    [Arguments("<table xmlns:d='urn:decoy' displayName='Sensors' ref='B2:C5'><tableColumns><d:tableColumn name='Id'/><tableColumn name='Value'/></tableColumns></table>")]
    public async Task RejectsNamespaceDecoys(string table)
    {
        await using var stream = ExcelTableFixture.Create(table: table);
        await Assert.That(async () => await ExcelWorkbook.ReadTablesAsync(stream, CancellationToken.None)).Throws<InvalidDataException>();
    }

    /// <summary>Ignores foreign-namespace decoys alongside valid same-namespace column metadata.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task IgnoresDecoysBesideValidColumns()
    {
        const string table = """
            <table xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main" xmlns:d="urn:decoy" displayName="Sensors" ref="B2:C5">
              <d:tableColumns><d:tableColumn name="ignored"/></d:tableColumns>
              <tableColumns count="2"><d:tableColumn name="ignored"/><tableColumn name="Id"/><tableColumn name="Value"/></tableColumns>
            </table>
            """;
        await using var stream = ExcelTableFixture.Create(table: table);
        var tables = await ExcelWorkbook.ReadTablesAsync(stream, CancellationToken.None);
        await Assert.That(tables.Count).IsEqualTo(1);
        await Assert.That(tables[0].Name).IsEqualTo(TableName);
        await Assert.That(tables[0].Columns.Count).IsEqualTo(ColumnCount);
        await Assert.That(tables[0].Columns[0]).IsEqualTo("Id");
        await Assert.That(tables[0].Columns[1]).IsEqualTo("Value");
        await Assert.That(stream.CanRead).IsTrue();
    }
}
