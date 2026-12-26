// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Retains binary arithmetic operands for reusable scalar and batch binding.</summary>
/// <typeparam name="T">Input row type.</typeparam>
/// <param name="left">Left operand reader.</param>
/// <param name="right">Right operand reader.</param>
/// <param name="operation">SQL operator spelling.</param>
internal sealed class SqlBinaryReader<T>(Func<T, object?> left, Func<T, object?> right, string operation)
{
    /// <summary>Gets or sets the projection type without obscuring operands from batch planning.</summary>
    internal string? ResultType { get; set; }

    /// <summary>Gets the left operand reader.</summary>
    internal Func<T, object?> Left { get; } = left;

    /// <summary>Gets the right operand reader.</summary>
    internal Func<T, object?> Right { get; } = right;

    /// <summary>Gets the SQL operator spelling.</summary>
    internal string Operation { get; } = operation;

    /// <summary>Evaluates both operands using scalar SQL arithmetic.</summary>
    /// <param name="row">Input row.</param>
    /// <returns>Arithmetic result, including SQL null.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal object? Read(T row) => SqlMath.Binary(Left(row), Right(row), Operation);

    /// <summary>Validates and evaluates the DIVIDE and MOD function forms.</summary>
    /// <param name="row">Input row.</param>
    /// <returns>Numeric quotient, remainder or SQL null.</returns>
    /// <exception cref="FormatException">An argument is not numeric.</exception>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal object? ReadQuotient(T row) => SqlQuotient.Evaluate(Operation, Left(row), Right(row));
}
