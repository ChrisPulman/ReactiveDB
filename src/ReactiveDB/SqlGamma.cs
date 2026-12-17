// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Real gamma and logarithmic gamma evaluation.</summary>
internal static class SqlGamma
{
    /// <summary>Reflection threshold.</summary>
    private const double Half = 0.5;

    /// <summary>Lanczos coefficients for a shift of seven.</summary>
    private static readonly double[] Coefficients = [676.5203681218851, -1259.1392167224028, 771.32342877765313, -176.61502916214059, 12.507343278686905,
        -0.13857109526572012, 9.9843695780195716e-6, 1.5056327351493116e-7];

    /// <summary>Evaluates gamma, including real poles and infinities.</summary>
    /// <param name="x">Operand.</param>
    /// <returns>Gamma value.</returns>
    internal static double Value(double x)
    {
        if (x == 0)
        {
            return Math.CopySign(double.PositiveInfinity, x);
        }

        if (double.IsNegativeInfinity(x) || (x < 0 && double.IsInteger(x)))
        {
            return double.NaN;
        }

        const int exactLimit = 23;
        if (x <= exactLimit && double.IsInteger(x))
        {
            var product = 1D;
            for (var factor = 2; factor < x; factor++)
            {
                product *= factor;
            }

            return product;
        }

        var magnitude = Math.Exp(LogAbsolute(x));
        return x < 0 ? Math.CopySign(magnitude, double.SinPi(x)) : magnitude;
    }

    /// <summary>Evaluates the natural logarithm of the absolute gamma value.</summary>
    /// <param name="x">Operand.</param>
    /// <returns>Logarithmic gamma value.</returns>
    internal static double LogAbsolute(double x)
    {
        if (double.IsNaN(x))
        {
            return double.NaN;
        }

        if (double.IsInfinity(x) || (x <= 0 && double.IsInteger(x)))
        {
            return double.PositiveInfinity;
        }

        if (x.CompareTo(1D) == 0)
        {
            return 0;
        }

        if (x < Half)
        {
            return Math.Log(Math.PI) - Math.Log(Math.Abs(double.SinPi(x))) - LogAbsolute(1 - x);
        }

        x--;
        const double initial = 0.99999999999980993;
        const double shift = 7.5;
        const double logRootTwoPi = 0.9189385332046727;
        var sum = initial;
        for (var i = 0; i < Coefficients.Length; i++)
        {
            sum += Coefficients[i] / (x + i + 1);
        }

        var t = x + shift;
        return logRootTwoPi + ((x + Half) * Math.Log(t)) - t + Math.Log(sum);
    }
}
