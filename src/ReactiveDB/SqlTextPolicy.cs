// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Collation of an operation, fixed at binding or read from a correlated row.</summary>
/// <param name="Fixed">Collation known at binding, or null.</param>
/// <param name="Deferred">Reads the collation when an operand belongs to an enclosing query, or null.</param>
internal readonly record struct SqlTextPolicy(SqlCollation? Fixed, Func<SqlCollation?>? Deferred = null)
{
    /// <summary>Diagnostic of a collated comparison with a value that is not text.</summary>
    private const string TextOperands = "COLLATE requires text operands.";

    /// <summary>Added when the collation belongs to a value inside a list, struct or map.</summary>
    private const string NestedOperands = $"{TextOperands} A list, struct or map that contains a collated value cannot be compared, grouped or sorted.";

    /// <summary>Gets a value indicating whether an operand can carry a collation.</summary>
    internal bool IsDefined => Fixed is not null || Deferred is not null;

    /// <summary>Gets the collation for the current row, or null.</summary>
    internal SqlCollation? Current => Deferred is null ? Fixed : Deferred();

    /// <summary>Combines two operands and rejects different explicit collations.</summary>
    /// <param name="left">First operand.</param>
    /// <param name="right">Second operand.</param>
    /// <returns>Collation of the operation.</returns>
    internal static SqlTextPolicy Combine(SqlTextPolicy left, SqlTextPolicy right)
    {
        if (!right.IsDefined)
        {
            return left;
        }

        if (!left.IsDefined)
        {
            return right;
        }

        return left.Deferred is null && right.Deferred is null
            ? new(SqlCollation.Resolve(left.Fixed, right.Fixed))
            : new(null, () => Join(left.Current, right.Current));
    }

    /// <summary>Finds the policy of a column.</summary>
    /// <param name="policies">Policies by column, or null.</param>
    /// <param name="index">Column position.</param>
    /// <returns>Policy, which is undefined when the columns have none.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static SqlTextPolicy At(SqlTextPolicy[]? policies, int index) => policies is null ? default : policies[index];

    /// <summary>Reads the collations of a row.</summary>
    /// <param name="policies">Policies by column, or null.</param>
    /// <returns>Collations by column, or null when no column has one.</returns>
    internal static SqlCollation?[]? Resolve(SqlTextPolicy[]? policies)
    {
        if (policies is null)
        {
            return null;
        }

        var collations = Array.ConvertAll(policies, static policy => policy.Current);
        return Array.Exists(collations, static collation => collation is not null) ? collations : null;
    }

    /// <summary>Describes a collated comparison with a value that is not text.</summary>
    /// <param name="value">Rejected value.</param>
    /// <returns>Error naming the unsupported operand.</returns>
    internal static FormatException NotText(object? value) => new(value is null or string || SqlInferredType.IsScalar(value) ? TextOperands : NestedOperands);

    /// <summary>Compares text with the collation and other values with the default order.</summary>
    /// <param name="fallback">Default value comparison.</param>
    /// <returns>Bound comparison.</returns>
    internal Comparison<object?> Compare(Comparison<object?> fallback)
    {
        if (!IsDefined)
        {
            return fallback;
        }

        var policy = this;
        return (x, y) =>
        {
            if (x is null || y is null || policy.Current is not { } current)
            {
                return fallback(x, y);
            }

            return x is string left && y is string right ? current.Compare(left, right) : throw NotText(x is string ? y : x);
        };
    }

    /// <summary>Describes a list whose elements have this collation.</summary>
    /// <returns>Collation of the list.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal SqlTextPolicy List() => Map(SqlCollation.Nested);

    /// <summary>Finds the collation of the elements of a list.</summary>
    /// <returns>Element collation, or none for an operand that is not a collated list.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal SqlTextPolicy Element() => Map(static policy => policy.Element);

    /// <summary>Finds the collation after expanding list levels.</summary>
    /// <param name="depth">Maximum number of levels.</param>
    /// <returns>Collation of the expanded elements.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal SqlTextPolicy Expand(int depth) => Map(policy =>
    {
        for (var level = 0; level < depth && policy.Element is { } element; level++)
        {
            policy = element;
        }

        return policy;
    });

    /// <summary>Describes a struct with a field that has this collation.</summary>
    /// <returns>Collation of the struct.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal SqlTextPolicy Field() => Map(static policy => ReferenceEquals(policy, SqlCollation.Binary) ? null : SqlCollation.Record);

    /// <summary>Joins the collations of one row.</summary>
    /// <param name="left">First collation.</param>
    /// <param name="right">Second collation.</param>
    /// <returns>Common collation, or null when neither operand has one.</returns>
    private static SqlCollation? Join(SqlCollation? left, SqlCollation? right) => left is null && right is null ? null : SqlCollation.Resolve(left, right);

    /// <summary>Converts the collation now or when it is read.</summary>
    /// <param name="convert">Conversion of a present collation.</param>
    /// <returns>Converted collation.</returns>
    private SqlTextPolicy Map(Func<SqlCollation, SqlCollation?> convert)
    {
        if (Deferred is not { } read)
        {
            return new(Fixed is null ? null : convert(Fixed));
        }

        return new(null, () => read() is { } policy ? convert(policy) : null);
    }
}
