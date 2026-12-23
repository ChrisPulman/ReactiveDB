// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks SQL access to the bundled time zone database version.</summary>
public sealed class ZoneMetadataSqlTests
{
    /// <summary>Embedded IANA release.</summary>
    private const string Release = "2025b";

    /// <summary>Reports the version as VARCHAR even when no rows are produced.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task VersionAndEmptySchema()
    {
        var database = new Database();
        var row = await database.Current.QuerySql("SELECT timezone_version() AS version, typeof(timezone_version()) AS kind", CancellationToken.None).SingleAsync();
        await Assert.That(row["version"]).IsEqualTo(Release);
        await Assert.That(row["kind"]).IsEqualTo("VARCHAR");
        var schema = await database.Current.QuerySql("DESCRIBE SELECT timezone_version() AS version WHERE FALSE", CancellationToken.None).SingleAsync();
        await Assert.That(schema["column_type"]).IsEqualTo("VARCHAR");
    }

    /// <summary>Rejects arguments to the zero-argument version function.</summary>
    /// <param name="expression">Invalid function call.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("timezone_version(1)")]
    [Arguments("timezone_version(NULL)")]
    [Arguments("timezone_version('UTC', 'UTC')")]
    public async Task RejectArguments(string expression) =>
        await Assert.That(async () => await new Database().Current.QuerySql($"SELECT {expression}", CancellationToken.None).ToArrayAsync()).Throws<FormatException>();

    /// <summary>Combines version metadata with named-zone temporal conversions in a projection.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ProjectsAlongsideZoneConversion()
    {
        const string sql = "SELECT timezone_version() AS first_version, "
            + "(TIMESTAMP '2001-02-16 20:38:40' AT TIME ZONE 'America/Denver' AT TIME ZONE 'UTC') AS utc_time, "
            + "timezone_version() AS second_version FROM (VALUES (1)) t(id)";
        var expected = DateTime.Parse("2001-02-17 03:38:40", System.Globalization.CultureInfo.InvariantCulture);
        await GroupingAssertions.CheckAsync(sql, [[Release, expected, Release]]);
    }
}
