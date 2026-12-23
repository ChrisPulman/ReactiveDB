// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks IEEE rounding declarations through empty and populated CTAS.</summary>
public sealed class IeeeRoundingSchemaTests
{
    /// <summary>Number of numeric projections.</summary>
    private const int ProjectionCount = 4;

    /// <summary>Rounded midpoint away from zero.</summary>
    private const double Away = 3;

    /// <summary>Rounded midpoint toward even and truncated result.</summary>
    private const double Even = 2;

    /// <summary>Retains FLOAT and DOUBLE declarations without sampling non-null rows.</summary>
    /// <param name="type">IEEE input declaration.</param>
    /// <param name="empty">Whether the input relation is empty.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("FLOAT", true)]
    [Arguments("FLOAT", false)]
    [Arguments("DOUBLE", true)]
    [Arguments("DOUBLE", false)]
    public async Task CtasPreservesIeeeResultTypes(string type, bool empty)
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync($"CREATE TABLE source(id INTEGER,v {type})", CancellationToken.None);
        _ = await database.ExecuteSqlAsync("INSERT INTO source VALUES (1,2.5),(2,NULL)", CancellationToken.None);
        var filter = empty ? " WHERE FALSE" : string.Empty;
        const string projection = "SELECT round(v,0) AS away,roundbankers(v,0) AS bankers,round_even(v,0) AS even,trunc(v,0) AS truncated FROM source";
        _ = await database.ExecuteSqlAsync($"CREATE TABLE rounded AS {projection}{filter}", CancellationToken.None);
        var schema = await database.Current.QuerySql("DESCRIBE rounded", CancellationToken.None).ToArrayAsync();
        await Assert.That(schema.Length).IsEqualTo(ProjectionCount);
        foreach (var column in schema)
        {
            await Assert.That(column["column_type"]).IsEqualTo(type == "FLOAT" ? "REAL" : type);
        }

        var rows = await database.Current.QuerySql("SELECT * FROM rounded", CancellationToken.None).ToArrayAsync();
        const int populatedRows = 2;
        await Assert.That(rows.Length).IsEqualTo(empty ? 0 : populatedRows);
        if (empty)
        {
            return;
        }

        var expectedClrType = type == "FLOAT" ? typeof(float) : typeof(double);
        foreach (var value in rows[0].Values)
        {
            await Assert.That(value!.GetType()).IsEqualTo(expectedClrType);
        }

        await Assert.That(Convert.ToDouble(rows[0]["away"], System.Globalization.CultureInfo.InvariantCulture)).IsEqualTo(Away);
        await Assert.That(Convert.ToDouble(rows[0]["bankers"], System.Globalization.CultureInfo.InvariantCulture)).IsEqualTo(Even);
        await Assert.That(Convert.ToDouble(rows[0]["even"], System.Globalization.CultureInfo.InvariantCulture)).IsEqualTo(Even);
        await Assert.That(Convert.ToDouble(rows[0]["truncated"], System.Globalization.CultureInfo.InvariantCulture)).IsEqualTo(Even);
        foreach (var value in rows[1].Values)
        {
            await Assert.That(value).IsNull();
        }
    }
}
