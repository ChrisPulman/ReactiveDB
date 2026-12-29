// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Reads a fixed-point literal as FLOAT when a FLOAT expression is compared with it.</summary>
internal static class SqlRealLiteral
{
    /// <summary>Applies the common type of a FLOAT expression and a fixed-point literal.</summary>
    /// <typeparam name="T">Row type.</typeparam>
    /// <param name="left">Left operand.</param>
    /// <param name="right">Right operand.</param>
    /// <param name="compare">Comparison of the operands in their own types.</param>
    /// <returns>The original comparison, unless exactly one operand is such a literal.</returns>
    internal static Comparison<object?> Bind<T>(Func<T, object?> left, Func<T, object?> right, Comparison<object?> compare)
    {
        if (Narrow(right, left) is { } second)
        {
            return (x, _) => compare(x, second);
        }

        return Narrow(left, right) is { } first ? (_, y) => compare(first, y) : compare;
    }

    /// <summary>Converts a literal as an assignment to a FLOAT column does.</summary>
    /// <typeparam name="T">Row type.</typeparam>
    /// <param name="literal">Possible literal.</param>
    /// <param name="other">Other operand.</param>
    /// <returns>FLOAT value, or null when the rule does not apply.</returns>
    private static object? Narrow<T>(Func<T, object?> literal, Func<T, object?> other)
    {
        const string real = "REAL";
        return literal.Target is SqlLiteralReader<T> { Value: decimal or ExactDecimal } constant && SqlCast.ScalarDeclaration(other) == real
            ? SqlCast.Resolve(real)(constant.Value!)
            : null;
    }
}
