// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks cosine metrics when a squared norm is subnormal.</summary>
public sealed class VectorMetricCosineTests
{
    /// <summary>Relative accuracy needed for unit-vector results.</summary>
    private const double Tolerance = 1e-12;

    /// <summary>A diagonal vector whose individual squared components are subnormal.</summary>
    private const string TinyDiagonal = "[2.4e-162, 2.4e-162]";

    /// <summary>A large vector pointing along the first axis.</summary>
    private const string LargeAxis = "[1e150, 0]";

    /// <summary>A large vector pointing against the first axis.</summary>
    private const string NegativeAxis = "[-1e150, 0]";

    /// <summary>A large vector perpendicular to the tiny diagonal.</summary>
    private const string Perpendicular = "[1e150, -1e150]";

    /// <summary>Supported vector function aliases.</summary>
    private static readonly string[] Prefixes = ["list", "array"];

    /// <summary>Rescales either operand when a subnormal squared norm would distort a normal product.</summary>
    /// <param name="left">First SQL vector.</param>
    /// <param name="right">Second SQL vector.</param>
    /// <param name="direction">Sign of the diagonal component, or zero for perpendicular vectors.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(TinyDiagonal, LargeAxis, 1)]
    [Arguments(LargeAxis, TinyDiagonal, 1)]
    [Arguments(TinyDiagonal, NegativeAxis, -1)]
    [Arguments(NegativeAxis, TinyDiagonal, -1)]
    [Arguments(TinyDiagonal, Perpendicular, 0)]
    [Arguments(Perpendicular, TinyDiagonal, 0)]
    public async Task SubnormalNorm_ReturnsDirectionAndDistance(string left, string right, int direction)
    {
        const double half = 0.5D;
        var similarity = direction * Math.Sqrt(half);
        var distance = 1D - similarity;
        foreach (var prefix in Prefixes)
        {
            var sql = $"SELECT {prefix}_cosine_similarity({left}, {right}) AS similarity, {prefix}_cosine_distance({left}, {right}) AS distance, ({left} <=> {right}) AS operator_distance";
            var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
            var actualSimilarity = await Assert.That(row["similarity"]).IsTypeOf<double>();
            var actualDistance = await Assert.That(row["distance"]).IsTypeOf<double>();
            var actualOperator = await Assert.That(row["operator_distance"]).IsTypeOf<double>();
            await Assert.That(Math.Abs(actualSimilarity - similarity)).IsLessThanOrEqualTo(Tolerance);
            await Assert.That(Math.Abs(actualDistance - distance)).IsLessThanOrEqualTo(Tolerance);
            await Assert.That(Math.Abs(actualOperator - distance)).IsLessThanOrEqualTo(Tolerance);
        }
    }
}
