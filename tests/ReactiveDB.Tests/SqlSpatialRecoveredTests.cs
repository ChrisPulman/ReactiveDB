// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exercises recovered functions through the public spatial SQL lifecycle.</summary>
public sealed class SqlSpatialRecoveredTests
{
    /// <summary>Checks materialized scalar results, visibility, nulls and diagnostics.</summary>
    /// <param name="name">Function name.</param>
    /// <param name="operand">SQL arguments.</param>
    /// <param name="expected">Expected text result.</param>
    /// <param name="geometry">Whether the result needs WKT formatting.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("ST_Envelope", "ST_Point(2,3)", "POINT (2 3)", true)]
    [Arguments("ST_XMin", "ST_Point(2,3)", "2", false)]
    [Arguments("ST_XMax", "ST_Point(2,3)", "2", false)]
    [Arguments("ST_YMin", "ST_Point(2,3)", "3", false)]
    [Arguments("ST_YMax", "ST_Point(2,3)", "3", false)]
    [Arguments("ST_Centroid", "ST_GeomFromText('LINESTRING (0 0,4 0)')", "POINT (2 0)", true)]
    [Arguments("ST_FlipCoordinates", "ST_Point(2,3)", "POINT (3 2)", true)]
    [Arguments("ST_Reverse", "ST_GeomFromText('LINESTRING (0 0,4 0)')", "LINESTRING (4 0, 0 0)", true)]
    [Arguments("ST_PointN", "ST_GeomFromText('LINESTRING (0 0,4 0)'),-1", "POINT (4 0)", true)]
    [Arguments("ST_StartPoint", "ST_GeomFromText('LINESTRING (0 0,4 0)')", "POINT (0 0)", true)]
    [Arguments("ST_EndPoint", "ST_GeomFromText('LINESTRING (0 0,4 0)')", "POINT (4 0)", true)]
    [Arguments("ST_NPoints", "ST_GeomFromText('LINESTRING (0 0,4 0)')", "2", false)]
    [Arguments("ST_NumPoints", "ST_GeomFromText('LINESTRING (0 0,4 0)')", "2", false)]
    public async Task LoadedFunctions(string name, string operand, string expected, bool geometry)
    {
        var database = new Database();
        var nullSql = $"SELECT {name}({(name == "ST_PointN" ? "NULL,1" : "NULL")}) AS value";
        await Assert.That(async () => await database.Current.QuerySql(nullSql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
        _ = await database.ExecuteSqlAsync("INSTALL spatial", CancellationToken.None);
        await Assert.That(async () => await database.Current.QuerySql(nullSql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
        _ = await database.ExecuteSqlAsync("LOAD spatial", CancellationToken.None);
        var expression = $"{name}({operand})";
        expression = geometry ? $"ST_AsText({expression})" : expression;
        _ = await database.ExecuteSqlAsync($"CREATE TABLE recovered AS SELECT {expression} AS value", CancellationToken.None);
        var row = await database.Current.QuerySql("SELECT value FROM recovered", CancellationToken.None).SingleAsync();
        await Assert.That(Convert.ToString(row["value"], System.Globalization.CultureInfo.InvariantCulture)).IsEqualTo(expected);
        var nullRow = await database.Current.QuerySql(nullSql, CancellationToken.None).SingleAsync();
        await Assert.That(nullRow["value"]).IsNull();
        await Assert.That(async () => await database.Current.QuerySql($"SELECT {name}()", CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
        var invalidOperand = name == "ST_PointN" ? "'invalid',1" : "'invalid'";
        await Assert.That(async () => await database.Current.QuerySql($"SELECT {name}({invalidOperand})", CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
    }
}
