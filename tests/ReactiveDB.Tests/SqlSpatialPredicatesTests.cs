// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks the spatial predicate binding contract.</summary>
public sealed class SqlSpatialPredicatesTests
{
    /// <summary>The contains function.</summary>
    private const string ContainsName = "ST_CONTAINS";

    /// <summary>The intersection function.</summary>
    private const string IntersectsName = "ST_INTERSECTS";

    /// <summary>Checks surface interiors, boundaries, holes and argument order.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Relationships()
    {
        foreach (var surface in new[] { "POLYGON ((0 0,10 0,10 10,0 10,0 0),(3 3,7 3,7 7,3 7,3 3))", "MULTIPOLYGON (((0 0,10 0,10 10,0 10,0 0),(3 3,7 3,7 7,3 7,3 3)))" })
        {
            var polygon = WktGeometry.Parse(surface, CancellationToken.None);
            foreach (var (text, contains, intersects) in new[]
            {
                ("POINT (1 1)", true, true), ("POINT (0 5)", false, true), ("POINT (3 5)", false, true),
                 ("POINT (5 5)", false, false), ("POINT (11 5)", false, false), ("POINT EMPTY", false, false),
            })
            {
                var point = WktGeometry.Parse(text, CancellationToken.None);
                await Assert.That(Evaluate("st_contains", polygon, point)).IsEqualTo(contains);
                await Assert.That(Evaluate("ST_WITHIN", point, polygon)).IsEqualTo(contains);
                await Assert.That(Evaluate(IntersectsName, polygon, point)).IsEqualTo(intersects);
                await Assert.That(Evaluate(IntersectsName, point, polygon)).IsEqualTo(intersects);
            }
        }
    }

    /// <summary>Checks null propagation and meaningful invalid operand rejection.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Validation()
    {
        var point = WktGeometry.Parse("POINT (0 0)", CancellationToken.None);
        var polygon = WktGeometry.Parse("POLYGON EMPTY", CancellationToken.None);
        await Assert.That(SqlSpatialPredicates.Bind<object>("unknown", [])).IsNull();
        await Assert.That(static () => SqlSpatialPredicates.Bind<object>(null!, [])).Throws<ArgumentNullException>();
        await Assert.That(static () => SqlSpatialPredicates.Bind<object>(ContainsName, null!)).Throws<ArgumentNullException>();
        await Assert.That(static () => SqlSpatialPredicates.Bind<object>(ContainsName, [])).Throws<FormatException>();
        await Assert.That(() => SqlSpatialPredicates.Bind<object>(ContainsName, [null!, _ => point])).Throws<FormatException>();
        await Assert.That(() => SqlSpatialPredicates.Bind<object>(ContainsName, [_ => point, _ => point, _ => point])).Throws<FormatException>();
        await Assert.That(Evaluate(ContainsName, null, point)).IsNull();
        await Assert.That(Evaluate(ContainsName, point, null)).IsNull();
        await Assert.That(() => Evaluate(ContainsName, "text", point)).Throws<FormatException>();
        await Assert.That(() => Evaluate(ContainsName, point, "text")).Throws<FormatException>();
        await Assert.That(() => Evaluate(ContainsName, point, point)).Throws<FormatException>();
        await Assert.That(() => Evaluate(ContainsName, polygon, polygon)).Throws<FormatException>();
        await Assert.That(() => Evaluate(IntersectsName, polygon, polygon)).Throws<FormatException>();
        await Assert.That(() => Evaluate("ST_WITHIN", polygon, point)).Throws<FormatException>();
        await Assert.That(Evaluate(ContainsName, polygon, point)).IsFalse();
        await Assert.That(Evaluate(IntersectsName, polygon, point)).IsFalse();
        await Assert.That(Evaluate(IntersectsName, point, point)).IsTrue();
        await Assert.That(Evaluate(IntersectsName, point, WktGeometry.Parse("POINT (1 0)", CancellationToken.None))).IsFalse();
        await Assert.That(Evaluate(IntersectsName, point, WktGeometry.Parse("POINT (0 1)", CancellationToken.None))).IsFalse();
        var empty = WktGeometry.Parse("POINT EMPTY", CancellationToken.None);
        await Assert.That(Evaluate(IntersectsName, empty, point)).IsFalse();
        await Assert.That(Evaluate(IntersectsName, point, empty)).IsFalse();
        await Assert.That(Evaluate(IntersectsName, empty, empty)).IsFalse();
        await Assert.That(Evaluate(IntersectsName, point, WktGeometry.Parse("POINT Z (0 0 1)", CancellationToken.None))).IsTrue();
    }

    /// <summary>Evaluates two constant operands through the binder.</summary>
    /// <param name="name">Function name.</param>
    /// <param name="left">Left operand.</param>
    /// <param name="right">Right operand.</param>
    /// <returns>Evaluated value.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static bool? Evaluate(string name, object? left, object? right) =>
        (bool?)SqlSpatialPredicates.Bind<object>(name, [_ => left, _ => right])!(new());
}
