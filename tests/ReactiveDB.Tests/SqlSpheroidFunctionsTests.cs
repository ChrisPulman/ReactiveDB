// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exercises bound ellipsoid measurements.</summary>
public sealed class SqlSpheroidFunctionsTests
{
    /// <summary>Distance name.</summary>
    private const string DistanceFunction = "ST_DISTANCE_SPHEROID";

    /// <summary>Proximity name.</summary>
    private const string WithinFunction = "ST_DWITHIN_SPHEROID";

    /// <summary>Checks invalid inputs and null propagation.</summary>
    /// <returns>Verification task.</returns>
    [Test]
    public async Task ValidatesArguments()
    {
        var point = WktGeometry.Parse("POINT(0 0)", default);
        await Assert.That(SqlSpheroidFunctions.Bind<int>("OTHER", [])).IsNull();
        await Assert.That(static () => SqlSpheroidFunctions.Bind<int>(null!, [])).Throws<ArgumentNullException>();
        await Assert.That(static () => SqlSpheroidFunctions.Bind<int>("OTHER", null!)).Throws<ArgumentNullException>();
        await Assert.That(static () => SqlSpheroidFunctions.Bind<int>(DistanceFunction, [])).Throws<FormatException>();
        await Assert.That(() => SqlSpheroidFunctions.Bind<int>(DistanceFunction, [_ => point, _ => point, _ => point, _ => point])).Throws<FormatException>();
        await Assert.That(SqlSpheroidFunctions.Bind<int>(DistanceFunction, [static _ => null, _ => point])!(0)).IsNull();
        await Assert.That(() => SqlSpheroidFunctions.Bind<int>(DistanceFunction, [static _ => 0, _ => point])!(0)).Throws<FormatException>();
        await Assert.That(() => SqlSpheroidFunctions.Bind<int>(DistanceFunction, [_ => point, static _ => 0])!(0)).Throws<FormatException>();
        var line = WktGeometry.Parse("LINESTRING(0 0,1 1)", default);
        await Assert.That(() => SqlSpheroidFunctions.Bind<int>(DistanceFunction, [_ => line, _ => point])!(0)).Throws<FormatException>();
        await Assert.That(() => SqlSpheroidFunctions.Bind<int>(DistanceFunction, [_ => point, _ => line])!(0)).Throws<FormatException>();
        await Assert.That(SqlSpheroidFunctions.Bind<int>(DistanceFunction, [_ => point, _ => point, static _ => "WGS84"])!(0)).IsEqualTo((object)0D);
        await Assert.That(() => SqlSpheroidFunctions.Bind<int>(DistanceFunction, [_ => point, _ => point, static _ => "unknown"])!(0)).Throws<FormatException>();
        foreach (var threshold in new[] { -1D, double.NaN, double.PositiveInfinity })
        {
            await Assert.That(() => SqlSpheroidFunctions.Bind<int>(WithinFunction, [_ => point, _ => point, _ => threshold])!(0)).Throws<ArgumentOutOfRangeException>();
        }

        var empty = WktGeometry.Parse("POINT EMPTY", default);
        await Assert.That(SqlSpheroidFunctions.Bind<int>(DistanceFunction, [_ => point, _ => empty])!(0)).IsNull();
    }

    /// <summary>Checks distance and empty behavior.</summary>
    /// <returns>Verification task.</returns>
    [Test]
    public async Task MeasuresPoints()
    {
        var point = WktGeometry.Parse("POINT(0 0)", default);
        var empty = WktGeometry.Parse("POINT EMPTY", default);
        var distance = SqlSpheroidFunctions.Bind<int>(DistanceFunction, [_ => point, _ => point])!;
        await Assert.That(distance(0)).IsEqualTo((object)0D);
        await Assert.That(SqlSpheroidFunctions.Bind<int>(DistanceFunction, [_ => empty, _ => point])!(0)).IsNull();
        await Assert.That((bool)SqlSpheroidFunctions.Bind<int>(WithinFunction, [_ => empty, _ => point, static _ => 0D])!(0)!).IsFalse();
        await Assert.That((bool)SqlSpheroidFunctions.Bind<int>(WithinFunction, [_ => point, _ => point, static _ => 0D, static _ => "GRS80"])!(0)!).IsTrue();
    }
}
