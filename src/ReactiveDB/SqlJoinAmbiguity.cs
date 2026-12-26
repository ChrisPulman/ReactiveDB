// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Finds the source bindings hidden by an ambiguous join column.</summary>
internal static class SqlJoinAmbiguity
{
    /// <summary>Rejects ambiguous names before attempting outer scope capture.</summary>
    /// <typeparam name="T">Input row.</typeparam>
    /// <param name="columns">Bindings.</param>
    /// <param name="symbol">Unresolved name.</param>
    /// <param name="predicate">Whether the expression is a predicate.</param>
    internal static void Check<T>(Dictionary<string, Func<T, object?>> columns, string symbol, bool predicate)
    {
        if (Candidates(columns, symbol) is { } candidates)
        {
            throw predicate ? SqlDiagnostic.AmbiguousPredicate(symbol, candidates) : SqlDiagnostic.Ambiguous(symbol, candidates);
        }
    }

    /// <summary>Finds qualified candidates for an unresolved bare name in a join scope.</summary>
    /// <typeparam name="T">Input row type.</typeparam>
    /// <param name="columns">Available bindings.</param>
    /// <param name="symbol">Unresolved identifier.</param>
    /// <returns>Qualified candidates in source order, or null when the name is not ambiguous.</returns>
    internal static string[]? Candidates<T>(Dictionary<string, Func<T, object?>> columns, string symbol)
    {
        if (typeof(T) != typeof(SqlJoinPair) || symbol.Contains('.'))
        {
            return null;
        }

        var name = SqlIdentifier.Decode(symbol);
        List<string>? matches = null;
        foreach (var key in columns.Keys)
        {
            var dot = key.IndexOf('.');
            if (dot > 0 && key.AsSpan(dot + 1).Equals(name, StringComparison.OrdinalIgnoreCase))
            {
                (matches ??= []).Add(key);
            }
        }

        return matches is { Count: > 1 } ? [.. matches] : null;
    }
}
