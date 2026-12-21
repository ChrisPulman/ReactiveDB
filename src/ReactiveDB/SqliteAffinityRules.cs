// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Resolves SQLite column affinities from declared type names.</summary>
internal static class SqliteAffinityRules
{
    /// <summary>Resolves the affinity using SQLite's ordered type-name rules.</summary>
    /// <param name="declaredType">The declared column type, or an empty string for no declaration.</param>
    /// <param name="strict">Whether the column belongs to a STRICT table.</param>
    /// <returns>The resolved affinity.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="declaredType"/> is null.</exception>
    /// <exception cref="InvalidDataException">The type is not valid in a STRICT table.</exception>
    internal static SqliteAffinity Resolve(string declaredType, bool strict)
    {
        ArgumentNullException.ThrowIfNull(declaredType);
        return strict ? ResolveStrict(declaredType) : ResolveOrdinary(declaredType);
    }

    /// <summary>Resolves a type name permitted in a STRICT table.</summary>
    /// <param name="declaredType">The declared column type.</param>
    /// <returns>The resolved affinity.</returns>
    /// <exception cref="InvalidDataException">The declared type is not valid for a STRICT table.</exception>
    private static SqliteAffinity ResolveStrict(string declaredType)
    {
        if (declaredType.Equals("INT", StringComparison.OrdinalIgnoreCase) || declaredType.Equals("INTEGER", StringComparison.OrdinalIgnoreCase))
        {
            return SqliteAffinity.Integer;
        }

        if (declaredType.Equals("TEXT", StringComparison.OrdinalIgnoreCase))
        {
            return SqliteAffinity.Text;
        }

        if (declaredType.Equals("BLOB", StringComparison.OrdinalIgnoreCase))
        {
            return SqliteAffinity.Blob;
        }

        if (declaredType.Equals("REAL", StringComparison.OrdinalIgnoreCase))
        {
            return SqliteAffinity.Real;
        }

        if (declaredType.Equals("ANY", StringComparison.OrdinalIgnoreCase))
        {
            return SqliteAffinity.Any;
        }

        throw new InvalidDataException($"Invalid SQLite STRICT column type: {declaredType}");
    }

    /// <summary>Applies SQLite's ordered affinity rules for an ordinary table.</summary>
    /// <param name="declaredType">The declared column type.</param>
    /// <returns>The resolved affinity.</returns>
    private static SqliteAffinity ResolveOrdinary(string declaredType)
    {
        if (declaredType.Contains("INT", StringComparison.OrdinalIgnoreCase))
        {
            return SqliteAffinity.Integer;
        }

        if (declaredType.Contains("CHAR", StringComparison.OrdinalIgnoreCase)
            || declaredType.Contains("CLOB", StringComparison.OrdinalIgnoreCase)
            || declaredType.Contains("TEXT", StringComparison.OrdinalIgnoreCase))
        {
            return SqliteAffinity.Text;
        }

        if (declaredType.Length == 0 || declaredType.Contains("BLOB", StringComparison.OrdinalIgnoreCase))
        {
            return SqliteAffinity.Blob;
        }

        return declaredType.Contains("REAL", StringComparison.OrdinalIgnoreCase)
            || declaredType.Contains("FLOA", StringComparison.OrdinalIgnoreCase)
            || declaredType.Contains("DOUB", StringComparison.OrdinalIgnoreCase)
            ? SqliteAffinity.Real
            : SqliteAffinity.Numeric;
    }
}
