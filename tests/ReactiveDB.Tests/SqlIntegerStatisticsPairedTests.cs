// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks integer regression projection against scalar SQL paired semantics.</summary>
public sealed class SqlIntegerStatisticsPairedTests
{
    /// <summary>Floating point comparison tolerance.</summary>
    private const double Tolerance = 1e-12;

    /// <summary>All non-weighted paired SQL operations.</summary>
    private static readonly string[] Operations =
    [
        "REGR_COUNT", "COVAR_POP", "COVAR_SAMP", "CORR", "REGR_AVGX", "REGR_AVGY",
        "REGR_SXX", "REGR_SYY", "REGR_SXY", "REGR_SLOPE", "REGR_INTERCEPT", "REGR_R2",
    ];

    /// <summary>Projects all paired statistics with scalar null and NaN behavior.</summary>
    /// <param name="scenario">Fixture selection.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("empty")]
    [Arguments("single")]
    [Arguments("constant_x")]
    [Arguments("constant_y")]
    [Arguments("regular")]
    public async Task ProjectionMatchesScalarSemantics(string scenario)
    {
        const int two = 2;
        const int three = 3;
        const int five = 5;
        const int seven = 7;
        (int[] X, int[] Y) data = scenario switch
        {
            "empty" => ([], []),
            "single" => ([two], [seven]),
            "constant_x" => ([two, two, two], [1, three, five]),
            "constant_y" => ([1, two, three], [seven, seven, seven]),
            _ => ([1, two, three], [three, five, seven]),
        };
        var (x, y) = data;
        var predictors = new IntegerBatch(x, null, null);
        var responses = new IntegerBatch(y, null, null);
        object state = predictors.RegressIntegers(responses, CancellationToken.None);
        SqlPairedStats? scalar = null;
        for (var index = 0; index < x.Length; index++)
        {
            (scalar ??= new()).Add(y[index], x[index], false);
        }

        foreach (var operation in Operations)
        {
            var expected = SqlPairedStats.Read(scalar, operation);
            var actual = SqlPairedStats.Read(state, operation);
            await CheckResultAsync(actual, expected);
        }
    }

    /// <summary>Counts are checked unsigned SQL integers, including overflow.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CountUsesCheckedUnsignedRepresentation()
    {
        const long count = (long)uint.MaxValue + 1;
        var moments = new IntegerMoments(count, 0, 0);
        object state = new IntegerRegression(moments, moments, 0);
        await Assert.That(() => SqlPairedStats.Read(state, "REGR_COUNT")).Throws<OverflowException>();
    }

    /// <summary>Compares a boxed result with the scalar oracle.</summary>
    /// <param name="actual">Integer projection result.</param>
    /// <param name="expected">Scalar SQL result.</param>
    /// <returns>Assertion completion.</returns>
    /// <exception cref="InvalidOperationException">The projection is not a double.</exception>
    private static async Task CheckResultAsync(object? actual, object? expected)
    {
        if (expected is null)
        {
            await Assert.That(actual).IsNull();
            return;
        }

        if (expected is uint count)
        {
            await Assert.That(actual).IsTypeOf<uint>();
            await Assert.That(actual).IsEqualTo(count);
            return;
        }

        await Assert.That(actual).IsTypeOf<double>();
        var number = actual is double value ? value : throw new InvalidOperationException("Expected a double result.");
        var baseline = (double)expected;
        if (double.IsNaN(baseline))
        {
            await Assert.That(double.IsNaN(number)).IsTrue();
            return;
        }

        await Assert.That(Math.Abs(number - baseline) <= Tolerance).IsTrue();
    }
}
