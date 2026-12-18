// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Tests spatial measurement binding and argument handling.</summary>
public sealed class SqlSpatialMeasurementsTests
{
    /// <summary>Length function name.</summary>
    private const string LengthFunction = "ST_LENGTH";

    /// <summary>Rectangle width.</summary>
    private const int Width = 4;

    /// <summary>Rectangle height.</summary>
    private const int Height = 3;

    /// <summary>Expected rectangle area.</summary>
    private const int Area = 12;

    /// <summary>Expected rectangle perimeter.</summary>
    private const int Perimeter = 14;

    /// <summary>Expected line length.</summary>
    private const int Length = 5;

    /// <summary>Checks row and constant evaluators and null propagation.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task MeasurementsAndNulls()
    {
        var line = new ManagedGeometry(GeometryKind.LineString, GeometryDimension.XY, [new(0, 0, 0, 0), new(Width, Height, 0, 0)], []);
        var ring = new ManagedGeometry(GeometryKind.LineString, GeometryDimension.XY, [new(0, 0, 0, 0), new(Width, 0, 0, 0), new(Width, Height, 0, 0), new(0, Height, 0, 0), new(0, 0, 0, 0)], []);
        var polygon = new ManagedGeometry(GeometryKind.Polygon, GeometryDimension.XY, [], [ring]);
        var area = SqlSpatialMeasurements.Bind<ManagedGeometry?>("ST_AREA", [static row => row])!;
        var perimeter = SqlSpatialMeasurements.Bind<ManagedGeometry?>("ST_PERIMETER", [static row => row])!;
        var length = SqlSpatialMeasurements.Bind<int>(LengthFunction, [_ => line])!;
        await Assert.That(area(polygon)).IsEqualTo((object)(double)Area);
        await Assert.That(perimeter(polygon)).IsEqualTo((object)(double)Perimeter);
        await Assert.That(length(0)).IsEqualTo((object)(double)Length);
        await Assert.That(area(null)).IsNull();
        await Assert.That(perimeter(null)).IsNull();
        await Assert.That(SqlSpatialMeasurements.Bind<int>(LengthFunction, [static _ => null])!(0)).IsNull();
        await Assert.That(area(line)).IsEqualTo((object)0D);
    }

    /// <summary>Checks unknown names, invalid arity, and invalid types.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task InvalidArguments()
    {
        await Assert.That(SqlSpatialMeasurements.Bind<int>("UNKNOWN", [])).IsNull();
        foreach (var name in new[] { "ST_AREA", "ST_PERIMETER", LengthFunction })
        {
            await Assert.That(() => SqlSpatialMeasurements.Bind<int>(name, [])).Throws<FormatException>();
            await Assert.That(() => SqlSpatialMeasurements.Bind<int>(name, [static _ => null, static _ => null])).Throws<FormatException>();
            var invalid = SqlSpatialMeasurements.Bind<int>(name, [static _ => "POINT(0 0)"])!;
            await Assert.That(() => invalid(0)).Throws<FormatException>();
        }
    }
}
