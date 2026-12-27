// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using Row = System.Collections.Generic.IReadOnlyDictionary<string, object?>;

namespace ReactiveDB;

/// <summary>Retains a joined pair and shares its accessors with every result of the same stage.</summary>
/// <param name="pair">Source rows.</param>
/// <param name="schema">Output bindings.</param>
internal sealed class SqlJoinLink(SqlJoinPair pair, SqlJoinSchema schema)
{
    /// <summary>Gets the bindings needed to replay this stage without retaining its plan.</summary>
    internal Dictionary<string, Func<SqlJoinPair, object?>> Bindings => schema.Columns;

    /// <summary>Gets the input for the bound column readers.</summary>
    internal SqlJoinPair Pair => pair;

    /// <summary>Reads a physical or previously joined input without copying its columns.</summary>
    /// <param name="row">Input or missing side of an outer join.</param>
    /// <param name="name">Bound column name.</param>
    /// <returns>Column value.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static object? Read(object? row, string name) => row is SqlJoinLink link ? link.Get(name) : ((Row?)row)?[name];

    /// <summary>Applies the stage accessor to this pair.</summary>
    /// <param name="name">Column name.</param>
    /// <returns>Cell value.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private object? Get(string name) => schema.Columns[name](pair);
}
