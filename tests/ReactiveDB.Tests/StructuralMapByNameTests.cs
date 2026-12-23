// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks structural map promotion in UNION ALL BY NAME.</summary>
public sealed class StructuralMapByNameTests
{
    /// <summary>Expected column type field in DESCRIBE.</summary>
    private const string ColumnType = "column_type";

    /// <summary>Expected column name field in DESCRIBE.</summary>
    private const string ColumnName = "column_name";

    /// <summary>First map column.</summary>
    private const string LeftMap = "left_map";

    /// <summary>Second map column.</summary>
    private const string RightMap = "right_map";

    /// <summary>Column only present on the second operand.</summary>
    private const string OnlyRight = "only_right";

    /// <summary>Expected promoted integral-keyed map.</summary>
    private const string NumericMap = "MAP(BIGINT, DOUBLE)";

    /// <summary>Expected promoted text-keyed map.</summary>
    private const string TextMap = "MAP(VARCHAR, DOUBLE)";

    /// <summary>Expected type of the added map column.</summary>
    private const string AddedMap = "MAP(INTEGER, INTEGER)";

    /// <summary>Expected second-row count.</summary>
    private const int Two = 2;

    /// <summary>Number of output columns.</summary>
    private const int ColumnCount = 3;

    /// <summary>Expected first text-map value.</summary>
    private const double FirstTextValue = 3D;

    /// <summary>Expected second text-map value.</summary>
    private const double SecondTextValue = 4D;

    /// <summary>Expected second numeric-map value.</summary>
    private const double SecondNumericValue = 5D;

    /// <summary>Key in the added map.</summary>
    private const int AddedKey = 7;

    /// <summary>Value in the added map.</summary>
    private const int AddedValue = 8;

    /// <summary>Aligns reordered maps by name, promotes both children and pads a missing column.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ReorderedAndMissingMaps_ArePromotedAndAligned()
    {
        var database = new Database();
        const string sql = "CREATE TABLE combined AS SELECT CAST(MAP([1], [2]) AS MAP(INTEGER, INTEGER)) AS left_map, "
            + "CAST(MAP(['a'], [3]) AS MAP(VARCHAR, INTEGER)) AS right_map "
            + "UNION ALL BY NAME SELECT CAST(MAP(['b'], [4]) AS MAP(VARCHAR, DOUBLE)) AS right_map, "
            + "CAST(MAP([2], [5]) AS MAP(BIGINT, DOUBLE)) AS LEFT_MAP, "
            + "CAST(MAP([7], [8]) AS MAP(INTEGER, INTEGER)) AS only_right";
        _ = await database.ExecuteSqlAsync(sql, CancellationToken.None);
        await CheckSchemaAsync(database, "combined");

        var rows = await database.Current.QuerySql("SELECT * FROM combined", CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(Two);
        var firstNumeric = await Assert.That(rows[0][LeftMap]).IsTypeOf<SqlMap>();
        var firstText = await Assert.That(rows[0][RightMap]).IsTypeOf<SqlMap>();
        var secondNumeric = await Assert.That(rows[1][LeftMap]).IsTypeOf<SqlMap>();
        var secondText = await Assert.That(rows[1][RightMap]).IsTypeOf<SqlMap>();
        var added = await Assert.That(rows[1][OnlyRight]).IsTypeOf<SqlMap>();
        await Assert.That(firstNumeric![0].Key).IsEqualTo(1L);
        await Assert.That(firstNumeric[0].Value).IsEqualTo((double)Two);
        await Assert.That(firstText![0].Key).IsEqualTo("a");
        await Assert.That(firstText[0].Value).IsEqualTo(FirstTextValue);
        await Assert.That(rows[0][OnlyRight]).IsNull();
        await Assert.That(secondNumeric![0].Key).IsEqualTo((long)Two);
        await Assert.That(secondNumeric[0].Value).IsEqualTo(SecondNumericValue);
        await Assert.That(secondText![0].Key).IsEqualTo("b");
        await Assert.That(secondText[0].Value).IsEqualTo(SecondTextValue);
        await Assert.That(added![0].Key).IsEqualTo(AddedKey);
        await Assert.That(added[0].Value).IsEqualTo(AddedValue);
    }

    /// <summary>Retains aligned map declarations even when operands return no rows or only nulls.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task EmptyAndNullRows_RetainAlignedMapDeclarations()
    {
        var database = new Database();
        const string left = "SELECT CAST(NULL AS MAP(INTEGER, INTEGER)) AS left_map, CAST(NULL AS MAP(VARCHAR, INTEGER)) AS right_map";
        const string right = "SELECT CAST(NULL AS MAP(VARCHAR, DOUBLE)) AS right_map, CAST(NULL AS MAP(BIGINT, DOUBLE)) AS LEFT_MAP, "
            + "CAST(NULL AS MAP(INTEGER, INTEGER)) AS only_right";
        _ = await database.ExecuteSqlAsync($"CREATE TABLE empty_maps AS {left} WHERE FALSE UNION ALL BY NAME {right} WHERE FALSE", CancellationToken.None);
        _ = await database.ExecuteSqlAsync($"CREATE TABLE null_maps AS {left} UNION ALL BY NAME {right}", CancellationToken.None);
        await CheckSchemaAsync(database, "empty_maps");
        await CheckSchemaAsync(database, "null_maps");

        await Assert.That((await database.Current.QuerySql("SELECT * FROM empty_maps", CancellationToken.None).ToArrayAsync()).Length).IsEqualTo(0);
        var rows = await database.Current.QuerySql("SELECT * FROM null_maps", CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(Two);
        foreach (var row in rows)
        {
            await Assert.That(row[LeftMap]).IsNull();
            await Assert.That(row[RightMap]).IsNull();
            await Assert.That(row[OnlyRight]).IsNull();
        }
    }

    /// <summary>Verifies output order and reconciled declarations without inspecting row values.</summary>
    /// <param name="database">Test database.</param>
    /// <param name="table">Result table.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    private static async Task CheckSchemaAsync(Database database, string table)
    {
        var columns = await database.Current.QuerySql($"DESCRIBE {table}", CancellationToken.None).ToArrayAsync();
        await Assert.That(columns.Length).IsEqualTo(ColumnCount);
        await Assert.That(columns[0][ColumnName]).IsEqualTo(LeftMap);
        await Assert.That(columns[1][ColumnName]).IsEqualTo(RightMap);
        await Assert.That(columns[2][ColumnName]).IsEqualTo(OnlyRight);
        await Assert.That(columns[0][ColumnType]).IsEqualTo(NumericMap);
        await Assert.That(columns[1][ColumnType]).IsEqualTo(TextMap);
        await Assert.That(columns[2][ColumnType]).IsEqualTo(AddedMap);
    }
}
