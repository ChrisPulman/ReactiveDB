// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks nearest-neighbor SQL ordering across extreme finite vector magnitudes.</summary>
public sealed class VectorMetricOrderingTests
{
    /// <summary>The projected metric alias.</summary>
    private const string Distance = "distance";

    /// <summary>Checks metric aliases preserve tiny distances and stable nearest-neighbor ties.</summary>
    /// <param name="metric">Distance expression.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("list_distance(v,[0e0,0e0])")]
    [Arguments("array_distance(v,[0e0,0e0])")]
    [Arguments("v <-> [0e0,0e0]")]
    public async Task NearestNeighborLimit(string metric)
    {
        var db = await CreateAsync();
        var sql = $"SELECT id, {metric} AS distance FROM vectors ORDER BY distance ASC NULLS LAST, id DESC LIMIT 3";
        var rows = await db.Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(Identifiers(rows)).IsEqualTo("6,5,4");
        await Assert.That(rows[0][Distance]).IsEqualTo(0D);
        const double tiny = 1e-300;
        await Assert.That(rows[1][Distance]).IsEqualTo(tiny);
        await Assert.That(rows[2][Distance]).IsEqualTo(tiny);
    }

    /// <summary>Checks finite huge and tiny values sort correctly with explicit null placement and tie breakers.</summary>
    /// <param name="clause">Ordering and pagination.</param>
    /// <param name="expected">Expected ordered identifiers.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("ASC NULLS LAST, id ASC", "6,4,5,3,2,1")]
    [Arguments("DESC NULLS FIRST, id ASC", "1,2,3,4,5,6")]
    [Arguments("DESC NULLS LAST, id DESC LIMIT 2", "2,3")]
    [Arguments("ASC NULLS FIRST, id ASC LIMIT 2", "1,6")]
    public async Task MagnitudesAndNullPlacement(string clause, string expected)
    {
        var db = await CreateAsync();
        var sql = $"SELECT id, list_distance(v,[0e0,0e0]) AS distance FROM vectors ORDER BY distance {clause}";
        var rows = await db.Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(Identifiers(rows)).IsEqualTo(expected);
        foreach (var row in rows)
        {
            if (row[Distance] is double value)
            {
                await Assert.That(double.IsFinite(value)).IsTrue();
            }
        }
    }

    /// <summary>Formats identifiers in their returned order.</summary>
    /// <param name="rows">Query result rows.</param>
    /// <returns>Comma-separated identifiers.</returns>
    private static string Identifiers(IReadOnlyDictionary<string, object?>[] rows)
    {
        var values = new object?[rows.Length];
        for (var index = 0; index < rows.Length; index++)
        {
            values[index] = rows[index]["id"];
        }

        return string.Join(',', values);
    }

    /// <summary>Creates vectors whose squared magnitudes would otherwise underflow or overflow.</summary>
    /// <returns>The populated database.</returns>
    private static async Task<Database> CreateAsync()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE vectors (id INTEGER, v DOUBLE[])", CancellationToken.None);
        const string insert = "INSERT INTO vectors VALUES (1,NULL),(2,[1e308,0e0]),(3,[2e-300,0e0]),"
            + "(4,[1e-300,0e0]),(5,[-1e-300,0e0]),(6,[0e0,0e0])";
        _ = await db.ExecuteSqlAsync(insert, CancellationToken.None);
        return db;
    }
}
