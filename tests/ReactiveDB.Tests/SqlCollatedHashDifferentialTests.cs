// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Compares optimized equality joins with predicate joins over repeated sensor keys.</summary>
public sealed class SqlCollatedHashDifferentialTests
{
    /// <summary>Sensor spellings and nulls.</summary>
    private const string SensorRows = "(VALUES (1, 'É'), (2, 'e'), (3, 'e'), (4, NULL), (5, 'Ö'), (6, 'o'), (7, 'z'))";

    /// <summary>Lookup spellings and nulls.</summary>
    private const string ReferenceRows = "(VALUES (11, 'e'), (12, 'E'), (13, NULL), (14, 'o'), (15, 'z'))";

    /// <summary>Ensures the comparison examines actual matches.</summary>
    private const int MinimumMatches = 1;

    /// <summary>Preserves match multiplicity, null exclusion and operand binding across execution paths.</summary>
    /// <param name="predicate">Direct equality expression.</param>
    /// <param name="collateKey">Whether the sensor key carries a comparison policy.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments("l.sensor = r.reference", true)]
    [Arguments("r.reference = l.sensor", true)]
    [Arguments("sensor = reference", true)]
    [Arguments("l.sensor = r.reference", false)]
    public async Task EqualityMatchesForcedPredicate(string predicate, bool collateKey)
    {
        var key = collateKey ? "sensor COLLATE nocase.noaccent" : "sensor";
        var source = $"FROM (SELECT id, {key} AS sensor, 'É' COLLATE nocase.noaccent AS label FROM {SensorRows} s(id, sensor)) l "
            + $"JOIN (SELECT id, reference FROM {ReferenceRows} t(id, reference)) r ON ";
        const string projection = "SELECT l.id AS sensor_id, r.id AS reference_id ";
        const string order = " ORDER BY sensor_id, reference_id";
        var database = new Database();
        var optimized = await database.Current.QuerySql(projection + source + predicate + order, CancellationToken.None).ToArrayAsync();
        var baseline = await database.Current.QuerySql($"{projection}{source}{predicate} AND l.id > 0{order}", CancellationToken.None).ToArrayAsync();
        await Assert.That(baseline.Length).IsGreaterThanOrEqualTo(MinimumMatches);
        await Assert.That(optimized.Length).IsEqualTo(baseline.Length);
        for (var index = 0; index < baseline.Length; index++)
        {
            await Assert.That(optimized[index]["sensor_id"]).IsEqualTo(baseline[index]["sensor_id"]);
            await Assert.That(optimized[index]["reference_id"]).IsEqualTo(baseline[index]["reference_id"]);
        }
    }
}
