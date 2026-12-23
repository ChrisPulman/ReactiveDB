// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks structural geometry storage equality and ordering.</summary>
public sealed class GeometryStorageComparerTests
{
    /// <summary>Checks equality, hashing, null and incompatible comparison contracts.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task EqualityContracts()
    {
        var left = Point(new(1, 0, 0, 0));
        var equal = Point(new(1, 0, 0, 0));
        await Assert.That(left.Equals(equal)).IsTrue();
        await Assert.That(left.Equals((object)equal)).IsTrue();
        await Assert.That(left.GetHashCode()).IsEqualTo(equal.GetHashCode());
        await Assert.That(Point(default).Equals((ManagedGeometry?)null)).IsFalse();
        await Assert.That(Point(default).Equals((object?)null)).IsFalse();
        await Assert.That(left.Equals("point")).IsFalse();
        await Assert.That(left.CompareTo((ManagedGeometry?)null)).IsEqualTo(1);
        await Assert.That(((IComparable)left).CompareTo(null)).IsEqualTo(1);
        await Assert.That(((IComparable)left).CompareTo(equal)).IsEqualTo(0);
        await Assert.That(() => ((IComparable)left).CompareTo("point")).Throws<ArgumentException>();
        var defaults = new ManagedGeometry(GeometryKind.Point, GeometryDimension.XY, default, default);
        var empty = new ManagedGeometry(GeometryKind.Point, GeometryDimension.XY, [], []);
        await Assert.That(defaults.Equals(empty)).IsTrue();
        await Assert.That(defaults.IsEmpty).IsTrue();
        await Assert.That(left.IsEmpty).IsFalse();
    }

    /// <summary>Checks each coordinate ordinate participates in lexicographic comparison.</summary>
    /// <param name="x">Changed horizontal ordinate.</param>
    /// <param name="y">Changed vertical ordinate.</param>
    /// <param name="z">Changed elevation.</param>
    /// <param name="m">Changed measure.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(1D, 0D, 0D, 0D)]
    [Arguments(0D, 1D, 0D, 0D)]
    [Arguments(0D, 0D, 1D, 0D)]
    [Arguments(0D, 0D, 0D, 1D)]
    public async Task Coordinates(double x, double y, double z, double m)
    {
        var lower = Point(new(0, 0, 0, 0));
        var upper = Point(new(x, y, z, m));
        await Assert.That(lower.CompareTo(upper) < 0).IsTrue();
        await Assert.That(upper.CompareTo(lower) > 0).IsTrue();
        await Assert.That(lower.Equals(upper)).IsFalse();
    }

    /// <summary>Checks kind, dimension, coordinate length and recursive child order.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task StructuralOrdering()
    {
        var point = Point(new(0, 0, 0, 0));
        ManagedGeometry[] ordered =
        [
            new(GeometryKind.Point, GeometryDimension.XY, [], []),
            point,
            new(GeometryKind.Point, GeometryDimension.XY, [new(0, 0, 0, 0), new(0, 0, 0, 0)], []),
            new(GeometryKind.Point, GeometryDimension.XYZ, [], []),
            new(GeometryKind.GeometryCollection, GeometryDimension.XY, [], []),
            new(GeometryKind.GeometryCollection, GeometryDimension.XY, [], [point]),
            new(GeometryKind.GeometryCollection, GeometryDimension.XY, [], [point, point]),
            new(GeometryKind.GeometryCollection, GeometryDimension.XY, [], [Point(new(1, 0, 0, 0))]),
        ];
        for (var index = 1; index < ordered.Length; index++)
        {
            await Assert.That(ordered[index - 1].CompareTo(ordered[index]) < 0).IsTrue();
        }

        var copy = new ManagedGeometry(GeometryKind.GeometryCollection, GeometryDimension.XY, [], [Point(new(0, 0, 0, 0))]);
        var original = new ManagedGeometry(GeometryKind.GeometryCollection, GeometryDimension.XY, [], [point]);
        await Assert.That(copy.Equals(original)).IsTrue();
        await Assert.That(copy.GetHashCode()).IsEqualTo(original.GetHashCode());
    }

    /// <summary>Constructs a single-coordinate point.</summary>
    /// <param name="coordinate">Point coordinate.</param>
    /// <returns>Immutable point.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static ManagedGeometry Point(in GeometryCoordinate coordinate) => new(GeometryKind.Point, GeometryDimension.XY, [coordinate], []);
}
