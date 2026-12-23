// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks the declared result precision of NEXTAFTER.</summary>
public sealed class IeeeNextAfterSchemaTests
{
    /// <summary>Column type returned by DESCRIBE.</summary>
    private const string ColumnType = "column_type";

    /// <summary>Describes typed operands before evaluating any rows, including through materialization.</summary>
    /// <param name="expression">NEXTAFTER expression.</param>
    /// <param name="expected">Expected SQL type.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("nextafter(f,g)", "REAL")]
    [Arguments("nextafter(f,d)", "DOUBLE")]
    [Arguments("nextafter(d,g)", "DOUBLE")]
    [Arguments("nextafter(f,i)", "DOUBLE")]
    [Arguments("nextafter(i,g)", "DOUBLE")]
    [Arguments("nextafter(i,i)", "DOUBLE")]
    [Arguments("nextafter(CAST(NULL AS FLOAT),g)", "REAL")]
    [Arguments("nextafter(f,CAST(NULL AS DOUBLE))", "DOUBLE")]
    [Arguments("nextafter(CAST(NULL AS FLOAT),CAST(NULL AS FLOAT))", "REAL")]
    [Arguments("nextafter(list_extract(fs,1),g)", "REAL")]
    [Arguments("nextafter(nextafter(f,g),g)", "REAL")]
    [Arguments("nextafter(f,nextafter(g,d))", "DOUBLE")]
    public async Task EmptyResultRetainsType(string expression, string expected)
    {
        var database = new Database();
        var token = CancellationToken.None;
        _ = await database.ExecuteSqlAsync("CREATE TABLE t (f FLOAT, g REAL, d DOUBLE, i INTEGER, fs FLOAT[])", token);
        var query = $"SELECT {expression} AS value FROM t WHERE FALSE";
        var schema = await database.Current.QuerySql($"DESCRIBE {query}", token).SingleAsync();
        await Assert.That(schema[ColumnType]).IsEqualTo(expected);
        await Assert.That(await database.Current.QuerySql(query, token).ToArrayAsync()).IsEmpty();
        _ = await database.ExecuteSqlAsync($"CREATE TABLE result AS {query}", token);
        var materialized = await database.Current.QuerySql("DESCRIBE result", token).SingleAsync();
        await Assert.That(materialized[ColumnType]).IsEqualTo(expected);
    }

    /// <summary>Matches the declared width when values are present and preserves typed nulls.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RuntimeValuesMatchDeclarations()
    {
        var database = new Database();
        var token = CancellationToken.None;
        _ = await database.ExecuteSqlAsync("CREATE TABLE t (f FLOAT, g REAL, d DOUBLE, i INTEGER, fs FLOAT[])", token);
        _ = await database.ExecuteSqlAsync("INSERT INTO t VALUES (1,2,2,2,[1])", token);
        const string query = "SELECT nextafter(f,g) AS single_value, nextafter(f,d) AS double_value, "
            + "nextafter(list_extract(fs,1),g) AS nested_value, nextafter(CAST(NULL AS FLOAT),g) AS missing FROM t";
        var row = await database.Current.QuerySql(query, token).SingleAsync();
        await Assert.That(row["single_value"]).IsEqualTo(float.BitIncrement(1F));
        await Assert.That(row["double_value"]).IsEqualTo(double.BitIncrement(1D));
        await Assert.That(row["nested_value"]).IsEqualTo(float.BitIncrement(1F));
        await Assert.That(row["missing"]).IsNull();
    }
}
