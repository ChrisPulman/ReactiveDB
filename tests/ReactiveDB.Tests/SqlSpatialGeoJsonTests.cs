// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Geometry expression conversion contracts.</summary>
public sealed class SqlSpatialGeoJsonTests
{
    /// <summary>Parsing name.</summary>
    private const string ReadName = "ST_GEOMFROMGEOJSON";

    /// <summary>Writing name.</summary>
    private const string WriteName = "ST_ASGEOJSON";

    /// <summary>Checks row composition and exact coordinate round trips.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task RoundTrip()
    {
        const string json = "{\"type\":\"Point\",\"coordinates\":[1.123456789012345,2,3]}";
        var read = SqlSpatialGeoJson.Bind<string>(ReadName, [static row => row])!;
        var write = SqlSpatialGeoJson.Bind(WriteName, [read])!;
        await Assert.That(write(json)).IsEqualTo(json);
        await Assert.That(read(null!)).IsNull();
        await Assert.That(SqlSpatialGeoJson.Bind<object?>(WriteName, [static row => row])!(null)).IsNull();
    }

    /// <summary>Rejects unsupported signatures.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Signatures()
    {
        await Assert.That(SqlSpatialGeoJson.Bind<int>("OTHER", [static _ => 1])).IsNull();
        await Assert.That(SqlSpatialGeoJson.Bind<int>(WriteName, [])).IsNull();
        await Assert.That(SqlSpatialGeoJson.Bind<int>(WriteName, [static _ => 1, static _ => 1])).IsNull();
        await Assert.That(static () => SqlSpatialGeoJson.Bind<int>(null!, [])).Throws<ArgumentNullException>();
        await Assert.That(static () => SqlSpatialGeoJson.Bind<int>(WriteName, null!)).Throws<ArgumentNullException>();
        await Assert.That(static () => SqlSpatialGeoJson.Bind<int>(WriteName, [null!])).Throws<ArgumentNullException>();
    }

    /// <summary>Rejects invalid values without swallowing conversion errors.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Errors()
    {
        await Assert.That(static () => SqlSpatialGeoJson.Bind<int>(WriteName, [static row => row])!(1)).Throws<FormatException>();
        await Assert.That(static () => SqlSpatialGeoJson.Bind<int>(ReadName, [static row => row])!(1)).Throws<FormatException>();
        await Assert.That(static () => SqlSpatialGeoJson.Bind<string>(ReadName, [static row => row])!("invalid")).Throws<FormatException>();
    }
}
