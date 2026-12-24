// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks route linear referencing through public spatial SQL.</summary>
public sealed class SpatialRouteIntegrationTests
{
    /// <summary>A bent route with unequal segment lengths.</summary>
    private const string Route = "ST_GeomFromText('LINESTRING (0 0, 6 0, 6 2)')";

    /// <summary>Checks interpolation uses the full route length.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task InterpolatesByLength()
    {
        var row = await Query($"""
            SELECT ST_AsText(ST_LineInterpolatePoint({Route},0)) AS first,
            ST_AsText(ST_LineInterpolatePoint({Route},0.5)) AS middle,
            ST_AsText(ST_LineInterpolatePoint({Route},1)) AS last
            """).SingleAsync();
        await Assert.That(row["first"]).IsEqualTo("POINT (0 0)");
        await Assert.That(row["middle"]).IsEqualTo("POINT (4 0)");
        await Assert.That(row["last"]).IsEqualTo("POINT (6 2)");
    }

    /// <summary>Checks a substring preserves the bend between its interpolated ends.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task ExtractsSubstringAcrossVertices()
    {
        var row = await Query($"""
            SELECT ST_AsText(ST_LineSubstring({Route},0.5,0.875)) AS part,
            ST_Length(ST_LineSubstring({Route},0.5,0.875)) AS length
            """).SingleAsync();
        await Assert.That(row["part"]).IsEqualTo("LINESTRING (4 0, 6 0, 6 1)");
        const double expectedLength = 3;
        await Assert.That(row["length"]).IsEqualTo(expectedLength);
    }

    /// <summary>Checks location produces a DOUBLE fraction and composes with interpolation.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task LocatesPointAsFraction()
    {
        var row = await Query($"""
            SELECT ST_LineLocatePoint({Route},ST_Point(4,1)) AS fraction,
            ST_AsText(ST_LineInterpolatePoint({Route},ST_LineLocatePoint({Route},ST_Point(4,1)))) AS nearest
            """).SingleAsync();
        await Assert.That(row["fraction"] is double).IsTrue();
        const double halfway = 0.5;
        await Assert.That(row["fraction"]).IsEqualTo(halfway);
        await Assert.That(row["nearest"]).IsEqualTo("POINT (4 0)");
    }

    /// <summary>Checks location participates in materialized SQL filtering.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task FiltersByLocatedFraction()
    {
        var rows = await Query($"SELECT i FROM range(3) t(i) WHERE ST_LineLocatePoint({Route},ST_Point(i * 2,0)) >= 0.5 ORDER BY i").ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(1);
        const int expectedIndex = 2;
        await Assert.That(Convert.ToInt32(rows[0]["i"], System.Globalization.CultureInfo.InvariantCulture)).IsEqualTo(expectedIndex);
    }

    /// <summary>Checks null propagation for every route argument.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task PropagatesNullArguments()
    {
        var row = await Query($"""
            SELECT ST_LineInterpolatePoint(NULL,0.5) AS interpolation_line,
            ST_LineInterpolatePoint({Route},NULL) AS interpolation_fraction,
            ST_LineSubstring(NULL,0,1) AS substring_line,
            ST_LineSubstring({Route},NULL,1) AS substring_start,
            ST_LineSubstring({Route},0,NULL) AS substring_end,
            ST_LineLocatePoint(NULL,ST_Point(0,0)) AS location_line,
            ST_LineLocatePoint({Route},NULL) AS location_point
            """).SingleAsync();
        foreach (var value in row.Values)
        {
            await Assert.That(value).IsNull();
        }
    }

    /// <summary>Checks installation alone does not activate route functions.</summary>
    /// <param name="expression">The route expression.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("ST_LineInterpolatePoint(NULL,0.5)")]
    [Arguments("ST_LineSubstring(NULL,0,1)")]
    [Arguments("ST_LineLocatePoint(NULL,NULL)")]
    public async Task RequiresLoadedExtension(string expression)
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("INSTALL spatial", CancellationToken.None);
        await Assert.That(async () => await database.Current.QuerySql($"SELECT {expression}", CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
    }

    /// <summary>Executes SQL after loading the spatial extension.</summary>
    /// <param name="sql">The SQL text.</param>
    /// <returns>The result stream.</returns>
    private static async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> Query(string sql)
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("LOAD spatial", CancellationToken.None);
        await foreach (var row in database.Current.QuerySql(sql, CancellationToken.None))
        {
            yield return row;
        }
    }
}
