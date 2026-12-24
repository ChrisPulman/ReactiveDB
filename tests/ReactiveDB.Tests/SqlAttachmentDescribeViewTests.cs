// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks metadata for views owned by attached catalogs.</summary>
public sealed class SqlAttachmentDescribeViewTests
{
    /// <summary>Column-name field returned by a description.</summary>
    private const string ColumnName = "column_name";

    /// <summary>Column-type field returned by a description.</summary>
    private const string ColumnType = "column_type";

    /// <summary>Descriptions follow chained views in their owner and do not evaluate projected expressions.</summary>
    /// <param name="statement">Attached view description command.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SHOW warehouse.nested")]
    [Arguments("DESC warehouse.nested")]
    [Arguments("DESCRIBE warehouse.nested")]
    [Arguments("SHOW warehouse.main.nested")]
    [Arguments("DESC warehouse.main.nested")]
    [Arguments("DESCRIBE warehouse.main.nested")]
    public async Task DescriptionUsesViewOwnerWithoutEvaluatingRows(string statement)
    {
        var token = CancellationToken.None;
        var primary = new Database();
        var attached = new Database();
        _ = await primary.ExecuteSqlAsync("CREATE TABLE items (id VARCHAR, label INTEGER)", token);
        _ = await primary.ExecuteSqlAsync("INSERT INTO items VALUES ('primary', 7)", token);
        _ = await attached.ExecuteSqlAsync("CREATE TABLE items (id BIGINT, label VARCHAR)", token);
        _ = await attached.ExecuteSqlAsync("INSERT INTO items VALUES (1, 'attached')", token);
        _ = await attached.ExecuteSqlAsync("CREATE VIEW selected AS SELECT label, id, CAST('bad' AS INTEGER) AS hazard FROM items", token);
        _ = await attached.ExecuteSqlAsync("CREATE VIEW nested (text_value, number_value, dangerous) AS SELECT label, id, hazard FROM selected", token);

        await using var connection = new DatabaseConnection(primary);
        await connection.AttachAsync("warehouse", attached, false, token);
        var columns = await connection.QuerySql(statement, token).ToArrayAsync(token);
        const int count = 3;
        await Assert.That(columns.Length).IsEqualTo(count);
        await Assert.That(columns[0][ColumnName]).IsEqualTo("text_value");
        await Assert.That(columns[0][ColumnType]).IsEqualTo("VARCHAR");
        await Assert.That(columns[1][ColumnName]).IsEqualTo("number_value");
        await Assert.That(columns[1][ColumnType]).IsEqualTo("BIGINT");
        await Assert.That(columns[2][ColumnName]).IsEqualTo("dangerous");
        await Assert.That(columns[2][ColumnType]).IsEqualTo("INTEGER");
    }
}
