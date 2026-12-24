// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.RegularExpressions;

namespace ReactiveDB;

/// <summary>Restricts a secondary index to rows satisfying a null test on one column.</summary>
/// <param name="Column">Predicate column in the current layout.</param>
/// <param name="IsNull">Whether to include missing values instead of populated values.</param>
internal sealed record SqlIndexGuard(string Column, bool IsNull)
{
    /// <summary>Gets the canonical SQL suffix for catalog display and export.</summary>
    internal string Clause => IsNull ? $" WHERE {Column} IS NULL" : $" WHERE {Column} IS NOT NULL";

    /// <summary>Binds a supported CREATE INDEX predicate.</summary>
    /// <param name="groups">Validated DDL captures.</param>
    /// <returns>Null for ordinary indexes.</returns>
    internal static SqlIndexGuard? Parse(GroupCollection groups) =>
        groups["guardColumn"] is { Success: true } column ? new(column.Value, !groups["guardNot"].Success) : null;

    /// <summary>Checks that one safe top-level conjunct guarantees membership.</summary>
    /// <param name="terms">Recognized query predicates.</param>
    /// <param name="position">Predicate column offset.</param>
    /// <returns>Whether all matching rows satisfy the index predicate.</returns>
    internal bool ImpliedBy(SqlPredicateTerm[] terms, int position)
    {
        foreach (var term in terms)
        {
            if (term.Offset == position && (term.Kind == SqlPredicateKind.IsNull) == IsNull)
            {
                return true;
            }
        }

        return false;
    }
}
