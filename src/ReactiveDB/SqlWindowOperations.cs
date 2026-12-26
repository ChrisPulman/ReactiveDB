// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Frozen;

namespace ReactiveDB;

/// <summary>Resolves the window names visible to SQL.</summary>
internal static class SqlWindowOperations
{
    /// <summary>Maps SQL names and aliases to window operations.</summary>
    private static readonly FrozenDictionary<string, SqlWindowOperation> Operations =
        new Dictionary<string, SqlWindowOperation>(StringComparer.OrdinalIgnoreCase)
        {
            ["ROW_NUMBER"] = SqlWindowOperation.RowNumber,
            ["RANK"] = SqlWindowOperation.Rank,
            ["DENSE_RANK"] = SqlWindowOperation.DenseRank,
            ["RANK_DENSE"] = SqlWindowOperation.DenseRank,
            ["PERCENT_RANK"] = SqlWindowOperation.PercentRank,
            ["CUME_DIST"] = SqlWindowOperation.CumulativeDistribution,
            ["NTILE"] = SqlWindowOperation.Tile,
            ["LAG"] = SqlWindowOperation.Lag,
            ["LEAD"] = SqlWindowOperation.Lead,
            ["NTH_VALUE"] = SqlWindowOperation.NthValue,
            ["FIRST_VALUE"] = SqlWindowOperation.FirstValue,
            ["LAST_VALUE"] = SqlWindowOperation.LastValue,
        }.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);

    /// <summary>Gets the names accepted by the window dispatch table.</summary>
    internal static IEnumerable<string> FunctionNames => Operations.Keys;

    /// <summary>Resolves a name to the operation selected by the window binder.</summary>
    /// <param name="name">SQL function name.</param>
    /// <returns>The function operation.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static SqlWindowOperation Find(string name) => Operations.GetValueOrDefault(name);
}
