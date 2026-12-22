// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks numerical range of Euclidean distance SQL operations.</summary>
public sealed class VectorMetricDistanceTests
{
    /// <summary>Relative error bound for finite nonzero results.</summary>
    private const double Tolerance = 1e-14;

    /// <summary>Preserves finite distances when intermediate squares would overflow or underflow.</summary>
    /// <param name="left">First vector expression.</param>
    /// <param name="right">Second vector expression.</param>
    /// <param name="expected">Expected Euclidean distance.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("[0,0]", "[3e200,4e200]", 5e200)]
    [Arguments("[1e200,1e200]", "[-2e200,-3e200]", 5e200)]
    [Arguments("[0,0]", "[3e-200,4e-200]", 5e-200)]
    [Arguments("[0,0]", "[1e200,1e-200]", 1e200)]
    [Arguments("[0,0]", "[1e308,1e308]", 1.4142135623730951e308)]
    [Arguments("[0]", "[5e-324]", double.Epsilon)]
    [Arguments("[-1e-323]", "[5e-324]", double.Epsilon * 3)]
    public async Task FiniteDistanceAcrossScales(string left, string right, double expected)
    {
        var sql = $"SELECT list_distance({left},{right}) AS l, array_distance({left},{right}) AS a, {left} <-> {right} AS op";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        foreach (var value in row.Values)
        {
            var distance = (double)value!;
            await Assert.That(double.IsFinite(distance)).IsTrue();
            await Assert.That(Math.Abs((distance / expected) - 1D)).IsLessThan(Tolerance);
        }
    }

    /// <summary>Returns zero for empty and equal vectors, and propagates null vectors.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ZeroAndNull()
    {
        const string sql = "SELECT list_distance([],[]), array_distance([0,-0.0],[0,0]), [1e200,1e-200] <-> [1e200,1e-200], "
            + "list_distance(NULL,[0]), array_distance([0],NULL), NULL <-> [0]";
        await GroupingAssertions.CheckAsync(sql, [[0D, 0D, 0D, null, null, null]]);
    }

    /// <summary>Returns infinity only when a finite pair has an unrepresentable distance.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task UnrepresentableDistance()
    {
        const string sql = "SELECT list_distance([1e308],[-1e308]), array_distance([1e308],[-1e308]), [1e308] <-> [-1e308]";
        await GroupingAssertions.CheckAsync(sql, [[double.PositiveInfinity, double.PositiveInfinity, double.PositiveInfinity]]);
    }
}
