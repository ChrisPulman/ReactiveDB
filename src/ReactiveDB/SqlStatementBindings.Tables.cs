// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Immutable;

namespace ReactiveDB;

/// <summary>Captures statically registered table sources along with scalar bindings.</summary>
internal sealed partial class SqlStatementBindings
{
    /// <summary>Gets the active table functions.</summary>
    internal ImmutableDictionary<string, ApplicationTableFunction> Tables { get; private init; } =
        ImmutableDictionary.Create<string, ApplicationTableFunction>(StringComparer.OrdinalIgnoreCase);

    /// <summary>Gets a value indicating whether expressions require scalar services.</summary>
    internal bool HasScalars => _spatial || !_functions.IsEmpty || !Aggregates.IsEmpty || !Restricted.IsEmpty;

    /// <summary>Creates the activation for a table bundle.</summary>
    /// <param name="functions">Validated registration snapshot.</param>
    /// <returns>Table bindings.</returns>
    internal static SqlStatementBindings ForTables(ImmutableDictionary<string, ApplicationTableFunction> functions) =>
        new(false, ImmutableDictionary.Create<string, BoundScalarFunction>(StringComparer.OrdinalIgnoreCase)) { Tables = functions };

    /// <summary>Combines disjoint export sets.</summary>
    /// <param name="left">Accumulated registrations.</param>
    /// <param name="right">New bundle.</param>
    /// <returns>Combined registrations.</returns>
    private static SqlStatementBindings Merge(SqlStatementBindings left, SqlStatementBindings right) =>
        new(left._spatial || right._spatial, left._functions.AddRange(right._functions))
        { Tables = left.Tables.AddRange(right.Tables), Aggregates = left.Aggregates.AddRange(right.Aggregates), Restricted = left.Restricted.AddRange(right.Restricted) };
}
