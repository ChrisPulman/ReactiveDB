// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Evaluates trigonometric scalar operations in double precision.</summary>
internal static class SqlTrigonometry
{
    /// <summary>Degrees in a half turn.</summary>
    private const double HalfTurn = 180;

    /// <summary>Converts a numeric SQL operand.</summary>
    /// <param name="value">Operand.</param>
    /// <returns>Double value.</returns>
    /// <exception cref="FormatException">The operand is not numeric.</exception>
    internal static double Number(object value) => SqlComparison.IsNumber(value)
        ? SqlWideMath.ToDouble(value)
        : throw new FormatException("Trigonometry requires numeric arguments.");

    /// <summary>Checks an inverse trigonometric domain.</summary>
    /// <param name="value">Operand.</param>
    /// <returns>Validated value.</returns>
    /// <exception cref="FormatException">The argument exceeds the domain.</exception>
    internal static double Domain(object value)
    {
        var number = Number(value);
        return number is < -1 or > 1 ? throw new FormatException("Argument is outside [-1, 1].") : number;
    }

    /// <summary>Converts radians to degrees.</summary>
    /// <param name="value">Operand.</param>
    /// <returns>Angle in degrees.</returns>
    internal static object Degrees(object value) => Number(value) * (HalfTurn / Math.PI);

    /// <summary>Converts degrees to radians.</summary>
    /// <param name="value">Operand.</param>
    /// <returns>Angle in radians.</returns>
    internal static object Radians(object value) => Number(value) * (Math.PI / HalfTurn);
}
