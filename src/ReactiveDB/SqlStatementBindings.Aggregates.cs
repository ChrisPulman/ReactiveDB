// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Immutable;

namespace ReactiveDB;

/// <summary>Captures statically registered aggregate functions for a statement.</summary>
internal sealed partial class SqlStatementBindings
{
    /// <summary>Gets the immutable active aggregate functions.</summary>
    internal ImmutableDictionary<string, ApplicationAggregateFunction> Aggregates { get; private init; } =
        ImmutableDictionary.Create<string, ApplicationAggregateFunction>(StringComparer.OrdinalIgnoreCase);

    /// <summary>Creates the activation for an aggregate bundle.</summary>
    /// <param name="functions">Validated registration snapshot.</param>
    /// <returns>Aggregate bindings.</returns>
    internal static SqlStatementBindings ForAggregates(ImmutableDictionary<string, ApplicationAggregateFunction> functions) =>
        new(false, ImmutableDictionary.Create<string, BoundScalarFunction>(StringComparer.OrdinalIgnoreCase)) { Aggregates = functions };

    /// <summary>Detects registered aggregate calls outside quoted SQL text.</summary>
    /// <param name="expression">SQL expression text.</param>
    /// <returns>Whether the expression calls an active application aggregate.</returns>
    internal bool CallsAggregate(string expression)
    {
        for (var match = Calls.Match(expression); match.Success; match = match.NextMatch())
        {
            if (Aggregates.ContainsKey(match.Groups["function"].Value))
            {
                return true;
            }
        }

        return false;
    }
}
