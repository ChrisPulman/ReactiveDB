// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.RegularExpressions;

namespace ReactiveDB;

/// <summary>Parses storage maintenance commands without evaluating user expressions.</summary>
internal static class SqlCheckpoint
{
    /// <summary>Complete command syntax, with an optional literal catalog argument.</summary>
    private static readonly Regex Statement = new(
        @"\A\s*(?:(?:FORCE\s+)?CHECKPOINT|CALL\s+(?:force_checkpoint|checkpoint)\s*\(\s*(?:'(?<catalog>(?:[^']|'')*)'\s*)?\))\s*;?\s*\z",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking,
        TimeSpan.FromSeconds(1));

    /// <summary>Recognizes maintenance and returns its explicit catalog, if present.</summary>
    /// <param name="sql">Prepared SQL.</param>
    /// <param name="catalog">Explicit catalog or null for the selected catalog.</param>
    /// <returns>Whether the statement is a checkpoint.</returns>
    internal static bool TryParse(string sql, out string? catalog)
    {
        var match = Statement.Match(SqlComments.Normalize(sql));
        catalog = match.Groups[nameof(catalog)].Success ? match.Groups[nameof(catalog)].Value.Replace("''", "'", StringComparison.Ordinal) : null;
        return match.Success;
    }

    /// <summary>Checks a direct handle's sole catalog name.</summary>
    /// <param name="catalog">Optional name.</param>
    /// <exception cref="KeyNotFoundException">An unknown catalog was specified.</exception>
    internal static void ValidateCatalog(string? catalog)
    {
        if (catalog is not null && !catalog.Equals(SqlInformation.Catalog, StringComparison.OrdinalIgnoreCase))
        {
            throw new KeyNotFoundException($"Unknown catalog '{catalog}'.");
        }
    }
}
