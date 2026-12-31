// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks exact planar relationships between general geometry pairs.</summary>
public sealed class GeometryPredicatesTests
{
    /// <summary>Checks boundary, crossing, hole and component relationships in both argument orders.</summary>
    /// <param name="first">The first WKT value.</param>
    /// <param name="second">The second WKT value.</param>
    /// <param name="intersects">The expected intersection.</param>
    /// <param name="contains">The expected forward containment.</param>
    /// <param name="within">The expected reverse containment.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("POINT (0 0)", "POINT (0 0)", true, true, true)]
    [Arguments("POINT (0 0)", "POINT (1 0)", false, false, false)]
    [Arguments("POINT (0 0)", "POINT (0 1)", false, false, false)]
    [Arguments("POINT Z (0 0 9)", "POINT M (0 0 2)", true, true, true)]
    [Arguments("LINESTRING (0 0,10 0)", "POINT (0 0)", true, false, false)]
    [Arguments("LINESTRING (0 0,10 0)", "POINT (10 0)", true, false, false)]
    [Arguments("LINESTRING (0 0,10 0)", "POINT (5 0)", true, true, false)]
    [Arguments("LINESTRING (0 0,10 0)", "POINT (5 1)", false, false, false)]
    [Arguments("LINESTRING (0 0,10 0)", "LINESTRING (3 0,7 0)", true, true, false)]
    [Arguments("LINESTRING (10 0,0 0)", "LINESTRING (7 0,3 0)", true, true, false)]
    [Arguments("LINESTRING (0 0,10 0)", "LINESTRING (10 0,20 0)", true, false, false)]
    [Arguments("LINESTRING (0 0,10 10)", "LINESTRING (0 10,10 0)", true, false, false)]
    [Arguments("LINESTRING (0 0,1 1)", "LINESTRING (2 3,3 2)", false, false, false)]
    [Arguments("LINESTRING (0 0,1 1)", "LINESTRING (2 -2,2 -1)", false, false, false)]
    [Arguments("LINESTRING (0 0,1 1)", "LINESTRING (2 3,3 3)", false, false, false)]
    [Arguments("LINESTRING (0 0,0 10)", "LINESTRING (0 3,0 7)", true, true, false)]
    [Arguments("LINESTRING (0 10,0 0)", "LINESTRING (0 7,0 3)", true, true, false)]
    [Arguments("LINESTRING (0 0,10 0,0 0)", "POINT (0 0)", true, true, false)]
    [Arguments("MULTILINESTRING ((0 0,5 0),(5 0,10 0))", "POINT (5 0)", true, true, false)]
    [Arguments("MULTILINESTRING ((0 0,5 0),(5 0,10 0),(5 0,5 5))", "POINT (5 0)", true, false, false)]
    [Arguments("MULTILINESTRING (EMPTY,(0 0,5 0))", "POINT (2 0)", true, true, false)]
    [Arguments("MULTILINESTRING ((0 0,5 0))", "POINT (6 0)", false, false, false)]
    [Arguments("MULTILINESTRING EMPTY", "POINT (0 0)", false, false, false)]
    [Arguments("MULTILINESTRING ((0 0,5 0),(5 0,10 0))", "LINESTRING (0 0,10 0)", true, true, true)]
    [Arguments("MULTIPOINT (0 0,5 0,10 0)", "LINESTRING (0 0,10 0)", true, false, true)]
    [Arguments("MULTIPOINT (0 0,5 0,10 0)", "MULTIPOINT (0 0,10 0)", true, true, false)]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task LinearRelationships(string first, string second, bool intersects, bool contains, bool within) =>
        Relationships(first, second, intersects, contains, within);

    /// <summary>Checks surface and collection relationships in both argument orders.</summary>
    /// <param name="first">The first WKT value.</param>
    /// <param name="second">The second WKT value.</param>
    /// <param name="intersects">The expected intersection.</param>
    /// <param name="contains">The expected forward containment.</param>
    /// <param name="within">The expected reverse containment.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("POLYGON ((0 0,10 0,10 10,0 10,0 0))", "LINESTRING (0 0,10 0)", true, false, false)]
    [Arguments("POLYGON ((0 0,10 0,10 10,0 10,0 0))", "LINESTRING (0 0,10 10)", true, true, false)]
    [Arguments("POLYGON ((0 0,10 0,10 10,0 10,0 0))", "LINESTRING (-1 5,11 5)", true, false, false)]
    [Arguments("POLYGON ((0 0,10 0,10 10,0 10,0 0))", "POLYGON ((0 0,10 0,10 10,0 10,0 0))", true, true, true)]
    [Arguments("POLYGON ((0 0,10 0,10 10,0 10,0 0))", "POLYGON ((2 2,8 2,8 8,2 8,2 2))", true, true, false)]
    [Arguments("POLYGON ((0 0,10 0,10 10,0 10,0 0))", "POLYGON ((10 0,20 0,20 10,10 10,10 0))", true, false, false)]
    [Arguments("POLYGON ((0 0,10 0,10 10,0 10,0 0))", "POLYGON ((10 10,20 10,20 20,10 20,10 10))", true, false, false)]
    [Arguments("POLYGON ((0 0,10 0,10 10,0 10,0 0),(3 3,7 3,7 7,3 7,3 3))", "LINESTRING (1 5,9 5)", true, false, false)]
    [Arguments("POLYGON ((0 0,10 0,10 10,0 10,0 0),(3 3,7 3,7 7,3 7,3 3))", "LINESTRING (3 3,7 3)", true, false, false)]
    [Arguments("POLYGON ((0 0,10 0,10 10,0 10,0 0),(3 3,7 3,7 7,3 7,3 3))", "POLYGON ((1 1,9 1,9 9,1 9,1 1))", true, false, false)]
    [Arguments("POLYGON ((0 0,10 0,10 10,0 10,0 0),(3 3,7 3,7 7,3 7,3 3))", "POLYGON ((4 4,6 4,6 6,4 6,4 4))", false, false, false)]
    [Arguments("POLYGON ((0 0,10 0,10 10,0 10,0 0),(3 3,7 3,7 7,3 7,3 3))", "POLYGON ((1 1,9 1,9 9,1 9,1 1),(2 2,8 2,8 8,2 8,2 2))", true, true, false)]
    [Arguments("MULTIPOLYGON (((0 0,2 0,2 2,0 2,0 0)),((4 0,6 0,6 2,4 2,4 0)))", "MULTIPOINT (1 1,5 1)", true, true, false)]
    [Arguments("MULTIPOLYGON (((0 0,2 0,2 2,0 2,0 0)),((4 0,6 0,6 2,4 2,4 0)))", "LINESTRING (1 1,5 1)", true, false, false)]
    [Arguments("GEOMETRYCOLLECTION (POLYGON ((0 0,2 0,2 2,0 2,0 0)),LINESTRING (4 0,6 0),POINT (8 0))", "MULTIPOINT (1 1,5 0,8 0)", true, true, false)]
    [Arguments("GEOMETRYCOLLECTION (POINT EMPTY,LINESTRING EMPTY,POLYGON EMPTY)", "POINT (0 0)", false, false, false)]
    [Arguments("GEOMETRYCOLLECTION (GEOMETRYCOLLECTION (POINT (0 0)))", "POINT (0 0)", true, true, true)]
    [Arguments("POINT EMPTY", "GEOMETRYCOLLECTION EMPTY", false, false, false)]
    [Arguments("POLYGON EMPTY", "POLYGON EMPTY", false, false, false)]
    [Arguments("LINESTRING EMPTY", "POINT (0 0)", false, false, false)]
    [Arguments("LINESTRING (0 0,3 1)", "LINESTRING (0 1,3 0)", true, false, false)]
    [Arguments("LINESTRING (0 0,3 1)", "LINESTRING (0 1,2 0)", true, false, false)]
    [Arguments("LINESTRING (0 0,1e308 1e308)", "LINESTRING (0 1e308,1e308 0)", true, false, false)]
    [Arguments("LINESTRING (0 0,1e-300 1e-300)", "LINESTRING (0 1e-300,1e-300 0)", true, false, false)]
    [Arguments("LINESTRING (0 0,1e-323 1e-323)", "LINESTRING (0 1e-323,1e-323 0)", true, false, false)]
    [Arguments("LINESTRING (0 0,5e-324 5e-324)", "LINESTRING (0 5e-324,5e-324 0)", true, false, false)]
    [Arguments("POINT (-1 -1)", "POINT (-1 -1)", true, true, true)]
    public async Task Relationships(string first, string second, bool intersects, bool contains, bool within)
    {
        var left = WktGeometry.Parse(first, CancellationToken.None);
        var right = WktGeometry.Parse(second, CancellationToken.None);
        await Assert.That(GeometryPredicates.Evaluate(left, right, false)).IsEqualTo(intersects);
        await Assert.That(GeometryPredicates.Evaluate(right, left, false)).IsEqualTo(intersects);
        await Assert.That(GeometryPredicates.Evaluate(left, right, true)).IsEqualTo(contains);
        await Assert.That(GeometryPredicates.Evaluate(right, left, true)).IsEqualTo(within);
    }

    /// <summary>Compares seeded rectangle relationships with independent interval arithmetic.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SeededRectangles()
    {
        const int seed = 33_619;
        const int count = 100;
        const int minimum = -10;
        const int maximum = 10;
        const int sizeLimit = 12;
        var random = new ReactiveDB.PowerLoss.SeededSequence(seed);
        for (var index = 0; index < count; index++)
        {
            var ax = random.Next(minimum, maximum);
            var ay = random.Next(minimum, maximum);
            var bx = random.Next(minimum, maximum);
            var by = random.Next(minimum, maximum);
            var aw = random.Next(1, sizeLimit);
            var ah = random.Next(1, sizeLimit);
            var bw = random.Next(1, sizeLimit);
            var bh = random.Next(1, sizeLimit);
            var first = Rectangle(ax, ay, aw, ah);
            var second = Rectangle(bx, by, bw, bh);
            var intersects = ax <= bx + bw && bx <= ax + aw && ay <= by + bh && by <= ay + ah;
            var contains = ax <= bx && ay <= by && ax + aw >= bx + bw && ay + ah >= by + bh;
            await Assert.That(GeometryPredicates.Evaluate(first, second, false)).IsEqualTo(intersects);
            await Assert.That(GeometryPredicates.Evaluate(first, second, true)).IsEqualTo(contains);
        }
    }

    /// <summary>Checks finite-coordinate validation and null guards.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Validation()
    {
        var point = WktGeometry.Parse("POINT (0 0)", CancellationToken.None);
        await Assert.That(() => GeometryPredicates.Evaluate(null!, point, true)).Throws<ArgumentNullException>();
        await Assert.That(() => GeometryPredicates.Evaluate(point, null!, false)).Throws<ArgumentNullException>();
        foreach (var coordinate in new[] { new GeometryCoordinate(double.NaN, 0, 0, 0), new GeometryCoordinate(0, double.PositiveInfinity, 0, 0) })
        {
            var invalid = new ManagedGeometry(GeometryKind.Point, GeometryDimension.XY, [coordinate], []);
            await Assert.That(() => GeometryPredicates.Evaluate(invalid, point, false)).Throws<FormatException>();
        }
    }

    /// <summary>A predicate that is already running stops when its query is cancelled.</summary>
    /// <param name="function">Predicate name in the statement.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("ST_Contains")]
    [Arguments("ST_Intersects")]
    [Arguments("ST_Within")]
    public async Task CancellationStopsEvaluation(string function)
    {
        using var source = new CancellationTokenSource();
        var rows = SqlQueryScope.Apply($"SELECT {function}(a, b) FROM t", CancelledRows(source), null, source.Token);
        await Assert.That(async () => await rows.ToArrayAsync()).Throws<OperationCanceledException>();
    }

    /// <summary>Cancels the query after its scan starts, and then evaluates a predicate.</summary>
    /// <param name="source">Query cancellation.</param>
    /// <returns>One row, when the evaluation ignores the cancellation.</returns>
    private static async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> CancelledRows(CancellationTokenSource source)
    {
        await source.CancelAsync();
        var square = Rectangle(0, 0, 1, 1);
        yield return new Dictionary<string, object?> { ["result"] = GeometryPredicates.Evaluate(square, square, true) };
    }

    /// <summary>Constructs an integer rectangle for the independent interval reference.</summary>
    /// <param name="x">The left ordinate.</param>
    /// <param name="y">The bottom ordinate.</param>
    /// <param name="width">The positive width.</param>
    /// <param name="height">The positive height.</param>
    /// <returns>The polygon.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static ManagedGeometry Rectangle(int x, int y, int width, int height) =>
        WktGeometry.Parse(
            string.Create(System.Globalization.CultureInfo.InvariantCulture, $"POLYGON (({x} {y},{x + width} {y},{x + width} {y + height},{x} {y + height},{x} {y}))"),
            CancellationToken.None);
}
