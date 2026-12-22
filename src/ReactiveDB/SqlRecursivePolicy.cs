// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.RegularExpressions;

namespace ReactiveDB;

/// <summary>Resolves positional text comparisons before enumerating a recursive component.</summary>
internal static class SqlRecursivePolicy
{
    /// <summary>Detaches seed declarations that do not describe all recursive rows.</summary>
    /// <param name="seed">Anchor result.</param>
    /// <returns>Recursive input retaining only positional collation metadata.</returns>
    internal static SqlResult Anchor(SqlResult seed) => seed with { Origin = Origin(seed.Origin?.Collations) };

    /// <summary>Inherits new policies from the step and rejects incompatible declarations.</summary>
    /// <param name="seed">Working relation with policies discovered so far.</param>
    /// <param name="step">Step bound against the previous set of policies.</param>
    /// <returns>Whether the step needs rebinding against additional explicit policies.</returns>
    /// <exception cref="FormatException">Recursive inputs have different widths or conflicting collations.</exception>
    internal static bool Merge(ref SqlResult seed, SqlResult step)
    {
        if (step.Names.Length != seed.Names.Length)
        {
            throw new FormatException("Recursive operands must project the same number of columns.");
        }

        if (step.Origin?.Collations is not { } incoming)
        {
            return false;
        }

        return Inherit(ref seed, incoming);
    }

    /// <summary>Extends the current policy array only for newly annotated columns.</summary>
    /// <param name="seed">Current recursive binding.</param>
    /// <param name="incoming">Step policies by position.</param>
    /// <returns>Whether any column gained a policy.</returns>
    private static bool Inherit(ref SqlResult seed, SqlCollation?[] incoming)
    {
        var current = seed.Origin?.Collations;
        SqlCollation?[]? merged = null;
        for (var i = 0; i < incoming.Length; i++)
        {
            if (incoming[i] is not { } policy)
            {
                continue;
            }

            if (current?[i] is { } existing)
            {
                _ = SqlCollation.Resolve(existing, policy);
                continue;
            }

            merged ??= current is null ? new SqlCollation?[incoming.Length] : [.. current];
            merged[i] = policy;
        }

        if (merged is null)
        {
            return false;
        }

        seed = seed with { Origin = Origin(merged) };
        return true;
    }

    /// <summary>Creates a metadata carrier only for annotated columns.</summary>
    /// <param name="policies">Policies by ordinal.</param>
    /// <returns>Collation metadata or null.</returns>
    private static SqlOrigin? Origin(SqlCollation?[]? policies) => policies is null ? null : new(null, Match.Empty) { Collations = policies };
}
