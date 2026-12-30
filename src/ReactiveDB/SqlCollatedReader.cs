// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Attaches comparison metadata without changing projected text.</summary>
/// <typeparam name="T">Input row type.</typeparam>
/// <param name="source">Underlying scalar accessor.</param>
/// <param name="collation">Explicit text comparison policy.</param>
/// <param name="inherited">Whether the policy comes from an operand, so values that are not text pass unchanged.</param>
internal sealed class SqlCollatedReader<T>(Func<T, object?> source, SqlCollation collation, bool inherited = false)
{
    /// <summary>Gets a value indicating whether every value is text.</summary>
    internal bool RequiresText => !inherited;

    /// <summary>Gets the explicit text comparison policy.</summary>
    private SqlCollation Collation => collation;

    /// <summary>Reads the current policy of an explicitly collated expression.</summary>
    /// <param name="read">Bound reader.</param>
    /// <returns>Explicit collation, if any.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static SqlCollation? Policy(Func<T, object?> read) => Of(read).Current;

    /// <summary>Finds the policy that an expression carries through type declarations.</summary>
    /// <param name="read">Bound reader.</param>
    /// <returns>Collation of the expression.</returns>
    internal static SqlTextPolicy Of(Func<T, object?> read)
    {
        var target = read.Target;
        while (true)
        {
            switch (target)
            {
                case SqlDeclaredReader<T> declared:
                {
                    target = declared.Source.Target;
                    break;
                }

                case SqlProjectionReader<T> projected:
                {
                    target = projected.Source.Target;
                    break;
                }

                case SqlCollatedReader<T> collated:
                    return new(collated.Collation);
                case SqlCorrelationReader<T> correlated:
                    return new(null, correlated.Policy);
                case SqlStructReader<T> record:
                    return record.Policy;
                default:
                    return default;
            }
        }
    }

    /// <summary>Finds the common policy of an operation and rejects different explicit collations.</summary>
    /// <param name="readers">Operand accessors.</param>
    /// <returns>Collation of the operation.</returns>
    internal static SqlTextPolicy Resolve(params ReadOnlySpan<Func<T, object?>> readers)
    {
        SqlTextPolicy policy = default;
        foreach (var read in readers)
        {
            policy = SqlTextPolicy.Combine(policy, Of(read));
        }

        return policy;
    }

    /// <summary>Copies an optional policy to a column without changing its returned text.</summary>
    /// <param name="read">Bound reader.</param>
    /// <param name="policy">Optional comparison policy.</param>
    /// <returns>The reader with its policy attached.</returns>
    internal static Func<T, object?> Attach(Func<T, object?> read, SqlCollation? policy)
    {
        if (policy is null)
        {
            return read;
        }

        return policy.IsNested ? Inherit(read, new(policy)) : new SqlCollatedReader<T>(read, policy).Read;
    }

    /// <summary>Copies the policy of a source column, which can belong to an enclosing query.</summary>
    /// <param name="read">Bound reader.</param>
    /// <param name="policy">Policy of the source column.</param>
    /// <returns>The reader with its policy attached.</returns>
    internal static Func<T, object?> Attach(Func<T, object?> read, SqlTextPolicy policy) =>
        policy.Deferred is null ? Attach(read, policy.Fixed) : Inherit(read, policy);

    /// <summary>Gives a result the policy of the operands it returns and keeps its declared type.</summary>
    /// <param name="read">Result reader.</param>
    /// <param name="policy">Policy of the returned operands.</param>
    /// <returns>The reader with its policy attached.</returns>
    internal static Func<T, object?> Inherit(Func<T, object?> read, SqlTextPolicy policy) => !policy.IsDefined || read.Target is ISqlStruct ? read : read.Target switch
    {
        SqlDeclaredReader<T> declared => declared.Collate(policy),
        SqlProjectionReader<T> projected => projected.Collate(policy),
        _ when policy.Deferred is { } deferred => new SqlCorrelationReader<T>(read, deferred).Read,
        _ => new SqlCollatedReader<T>(read, policy.Fixed!, true).Read,
    };

    /// <summary>Resolves operand metadata once while binding a comparison.</summary>
    /// <param name="left">Left accessor.</param>
    /// <param name="right">Right accessor.</param>
    /// <param name="fallback">Default value comparison.</param>
    /// <returns>Comparison honoring explicit collation and null ordering.</returns>
    internal static Comparison<object?> Compare(Func<T, object?> left, Func<T, object?> right, Comparison<object?> fallback)
    {
        var policy = Resolve(left, right);
        return policy.IsDefined ? policy.Compare(fallback) : SqlRealLiteral.Bind(left, right, fallback);
    }

    /// <summary>Reads the original text, preserving SQL nulls.</summary>
    /// <param name="row">Input row.</param>
    /// <returns>Unmodified text or null.</returns>
    /// <exception cref="FormatException">The input is not text.</exception>
    internal object? Read(T row) => source(row) switch
    {
        null => null,
        string text => text,
        var value when inherited => value,
        _ => throw new FormatException("COLLATE requires text."),
    };
}
