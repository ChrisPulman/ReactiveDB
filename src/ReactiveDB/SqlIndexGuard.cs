// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text.RegularExpressions;

namespace ReactiveDB;

/// <summary>Restricts a secondary index to rows satisfying a single column predicate.</summary>
/// <param name="Column">Predicate column in the current layout.</param>
/// <param name="IsNull">Whether a null test includes missing values.</param>
/// <param name="Integer">Signed equality literal, or null for a null test.</param>
internal sealed record SqlIndexGuard(string Column, bool IsNull, long? Integer = null)
{
    /// <summary>Gets the canonical SQL suffix for catalog display and export.</summary>
    internal string Clause => Integer is { } number
        ? $" WHERE {Column} = {number.ToString(CultureInfo.InvariantCulture)}"
        : $" WHERE {Column} IS {(IsNull ? "NULL" : "NOT NULL")}";

    /// <summary>Binds a supported CREATE INDEX predicate.</summary>
    /// <param name="groups">Validated DDL captures.</param>
    /// <returns>Null for ordinary indexes.</returns>
    /// <exception cref="FormatException">The literal exceeds signed 64-bit storage.</exception>
    internal static SqlIndexGuard? Parse(GroupCollection groups)
    {
        if (groups["guardColumn"] is not { Success: true } column)
        {
            return null;
        }

        if (groups["guardInteger"] is not { Success: true } literal)
        {
            return new(column.Value, !groups["guardNot"].Success);
        }

        return long.TryParse(literal.ValueSpan, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var number)
            ? new(column.Value, false, number)
            : throw new FormatException("Partial index literal exceeds BIGINT.");
    }

    /// <summary>Checks whether the predicate is exact in the target column type.</summary>
    /// <param name="column">Storage column.</param>
    /// <returns>True for null tests and representable signed integer predicates.</returns>
    internal bool Supports(SqlColumn column) =>
        Integer is null || column.Stores("BIGINT") || (column.Stores("INTEGER") && Integer is >= int.MinValue and <= int.MaxValue);

    /// <summary>Tests a stored cell without boxing the literal.</summary>
    /// <param name="value">Physical column value.</param>
    /// <returns>Whether to include this row.</returns>
    internal bool Includes(object? value)
    {
        if (Integer is not { } number)
        {
            return (value is null) == IsNull;
        }

        return value is long wide ? wide == number : value is int narrow && narrow == number;
    }

    /// <summary>Checks that one safe top-level conjunct guarantees membership.</summary>
    /// <param name="terms">Recognized query predicates.</param>
    /// <param name="position">Predicate column offset.</param>
    /// <returns>Whether all matching rows satisfy the index predicate.</returns>
    internal bool ImpliedBy(SqlPredicateTerm[] terms, int position)
    {
        foreach (var term in terms)
        {
            if (term.Offset != position)
            {
                continue;
            }

            if (Integer is null ? (term.Kind == SqlPredicateKind.IsNull) == IsNull : term.Kind == SqlPredicateKind.Equality && Includes(term.Key))
            {
                return true;
            }
        }

        return false;
    }
}
