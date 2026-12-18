// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks SQL spatial scalar integration.</summary>
public sealed class SpatialScalarTests
{
    /// <summary>Checks nested geometry construction and inspection.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Scalars()
    {
        const double two = 2D;
        const double three = 3D;
        await CheckAsync(
            "SELECT ST_X(ST_Point(1,2)), ST_Y(ST_Point(1,2)), ST_AsText(ST_Point(1,2)), "
            + "ST_GeometryType(ST_Point(1,2)), ST_IsEmpty(ST_Point(1,2))",
            [[1D, two, "POINT (1 2)", "POINT", false]]);
        await CheckAsync(
            "SELECT ST_AsText(ST_GeomFromText('LINESTRING (0 0,1 1)')), ST_IsEmpty(ST_GeomFromText('POINT EMPTY')), ST_X(ST_GeomFromText('POINT EMPTY'))",
            [["LINESTRING (0 0, 1 1)", true, null]]);
        await CheckAsync(
            "SELECT ST_Point(NULL,2), ST_Point(1,NULL), ST_X(NULL), ST_Y(NULL), ST_AsText(NULL), ST_GeomFromText(NULL), ST_GeometryType(NULL), ST_IsEmpty(NULL)",
            [[null, null, null, null, null, null, null, null]]);
        await CheckAsync(
            "SELECT ST_X(ST_Point(i, i+1))+1 FROM (VALUES (2)) t(i) WHERE ST_Y(ST_Point(i,i))=2",
            [[three]]);
    }

    /// <summary>Leaves unrelated scalar names for the next binder.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task UnknownNames()
    {
        foreach (var name in new[] { string.Empty, "ST_", "ST_A", "ST_Q", "ST_XXXXX", "ST_YYYYYY", "ST_XXXXXXXXX", "ST_YYYYYYYYYYYY" })
        {
            await Assert.That(SqlSpatial.Bind<object>(name, [])).IsNull();
        }
    }

    /// <summary>Rejects malformed geometry, types and signatures.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Invalid()
    {
        foreach (var expression in new[]
        {
            "ST_Point(CAST('NaN' AS DOUBLE),2)",
            "ST_Point(1)",
            "ST_X(1,2)",
            "ST_Point('a',2)",
            "ST_GeomFromText(1)",
            "ST_GeomFromText('bad')",
            "ST_X('POINT (1 2)')",
            "ST_Y(ST_GeomFromText('LINESTRING (0 0,1 1)'))",
        })
        {
            await Assert.That(async () => await (await StatementActivationTests.LoadedAsync()).QuerySql($"SELECT {expression}", CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
        }
    }

    /// <summary>Checks all cells against an explicitly activated snapshot.</summary>
    /// <param name="sql">Statement.</param>
    /// <param name="expected">Expected cells.</param>
    /// <returns>Completion.</returns>
    private static async Task CheckAsync(string sql, object?[][] expected)
    {
        var snapshot = await StatementActivationTests.LoadedAsync();
        var query = snapshot.QuerySql(sql, CancellationToken.None);
        const int passes = 2;
        for (var pass = 0; pass < passes; pass++)
        {
            var rows = await query.ToArrayAsync();
            await Assert.That(rows.Length).IsEqualTo(expected.Length);
            for (var index = 0; index < rows.Length; index++)
            {
                var column = 0;
                foreach (var value in rows[index].Values)
                {
                    await Assert.That(value).IsEqualTo(expected[index][column]);
                    column++;
                }

                await Assert.That(column).IsEqualTo(expected[index].Length);
            }
        }
    }
}
