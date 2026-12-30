// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Attaches comparison metadata without changing projected text.</summary>
/// <typeparam name="T">Input row type.</typeparam>
/// <param name="source">Underlying scalar accessor.</param>
/// <param name="collation">Explicit text comparison policy.</param>
internal sealed class SqlCollatedReader<T>(Func<T, object?> source, SqlCollation collation)
{
    /// <summary>Gets the explicit text comparison policy.</summary>
    internal SqlCollation Collation => collation;

    /// <summary>Reads the policy of an explicitly collated expression.</summary>
    /// <param name="read">Bound reader.</param>
    /// <returns>Explicit collation, if any.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static SqlCollation? Policy(Func<T, object?>? read) => read?.Target is SqlCorrelationReader<T> correlated ? correlated.Policy : (read?.Target as SqlCollatedReader<T>)?.Collation;

    /// <summary>Copies an optional policy to another reader without changing its returned text.</summary>
    /// <param name="read">Bound reader.</param>
    /// <param name="policy">Optional comparison policy.</param>
    /// <returns>The reader with its policy attached.</returns>
    internal static Func<T, object?> Attach(Func<T, object?> read, SqlCollation? policy) => policy is null ? read : new SqlCollatedReader<T>(read, policy).Read;

    /// <summary>Resolves operand metadata once while binding a comparison.</summary>
    /// <param name="left">Left accessor.</param>
    /// <param name="right">Right accessor.</param>
    /// <param name="fallback">Default value comparison.</param>
    /// <returns>Comparison honoring explicit collation and null ordering.</returns>
    internal static Comparison<object?> Compare(Func<T, object?> left, Func<T, object?> right, Comparison<object?> fallback)
    {
        var first = left.Target as SqlCollatedReader<T>;
        var second = right.Target as SqlCollatedReader<T>;
        var dynamicPolicy = left.Target is SqlCorrelationReader<T> || right.Target is SqlCorrelationReader<T>;
        if (first is null && second is null && !dynamicPolicy)
        {
            return SqlRealLiteral.Bind(left, right, fallback);
        }

        var policy = dynamicPolicy ? null : SqlCollation.Resolve(first?.Collation, second?.Collation);
        return (x, y) =>
        {
            if (x is null || y is null)
            {
                return fallback(x, y);
            }

            var current = policy;
            if (dynamicPolicy)
            {
                var leftPolicy = Policy(left);
                var rightPolicy = Policy(right);
                if (leftPolicy is null && rightPolicy is null)
                {
                    return fallback(x, y);
                }

                current = SqlCollation.Resolve(leftPolicy, rightPolicy);
            }

            return x is string a && y is string b ? current!.Compare(a, b) : throw new FormatException("COLLATE requires text operands.");
        };
    }

    /// <summary>Resolves the collation of an operation.</summary>
    /// <param name="readers">Operand accessors.</param>
    /// <returns>Collated comparison, or null when no operand has a collation.</returns>
    internal static Comparison<object?>? ExplicitOrder(params ReadOnlySpan<Func<T, object?>?> readers)
    {
        SqlCollation? policy = null;
        foreach (var read in readers)
        {
            policy = Policy(read) is { } current ? SqlCollation.Resolve(policy, current) : policy;
        }

        return policy is null ? null : new SqlOrder(string.Empty, false, false, policy).Compare;
    }

    /// <summary>Rejects comparison metadata where the operation has only ordinal semantics.</summary>
    /// <param name="readers">Operands of the operation.</param>
    /// <exception cref="FormatException">An operand carries a collation.</exception>
    internal static void RequireUncollated(params ReadOnlySpan<Func<T, object?>> readers)
    {
        foreach (var read in readers)
        {
            if (Policy(read) is not null)
            {
                throw new FormatException("This operation does not support COLLATE.");
            }
        }
    }

    /// <summary>Reads the original text, preserving SQL nulls.</summary>
    /// <param name="row">Input row.</param>
    /// <returns>Unmodified text or null.</returns>
    /// <exception cref="FormatException">The input is not text.</exception>
    internal object? Read(T row) => source(row) switch
    {
        null => null,
        string text => text,
        _ => throw new FormatException("COLLATE requires text."),
    };
}
