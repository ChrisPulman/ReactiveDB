// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.RegularExpressions;

namespace ReactiveDB;

/// <summary>Represents a validated catalog attachment or detachment.</summary>
/// <param name="Alias">Local catalog name.</param>
/// <param name="Path">File name, memory marker, or null to detach.</param>
/// <param name="ReadOnly">Reject writes through this binding.</param>
internal readonly record struct SqlAttachmentCommand(string Alias, string? Path, bool ReadOnly)
{
    /// <summary>Control statement syntax after SQL comment removal.</summary>
    private static readonly Regex Statement = new(
        @"\A\s*(?:ATTACH\s+'(?<path>(?:[^']|'')+)'\s+AS\s+(?<alias>\w+)(?:\s*\(\s*(?<mode>READ_ONLY|READ_WRITE)\s*\))?|DETACH\s+(?<alias>\w+))\s*;?\s*\z",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking,
        TimeSpan.FromSeconds(1));

    /// <summary>Simple aliases excluding built-in catalogs.</summary>
    private static readonly Regex Identifier = new(
        @"\A[A-Za-z_][A-Za-z_0-9]*\z",
        RegexOptions.CultureInvariant | RegexOptions.NonBacktracking,
        TimeSpan.FromSeconds(1));

    /// <summary>Parses a control statement without including file names in diagnostics.</summary>
    /// <param name="sql">Statement text.</param>
    /// <returns>The command or null for normal SQL.</returns>
    /// <exception cref="FormatException">Malformed control statement.</exception>
    internal static SqlAttachmentCommand? Parse(string sql)
    {
        sql = SqlComments.Normalize(sql);
        var text = sql.AsSpan().TrimStart();
        if (!text.StartsWith("ATTACH", StringComparison.OrdinalIgnoreCase) && !text.StartsWith("DETACH", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var first = SqlTokens.Tokenize(sql)[0];
        if (SqlTokens.Upper(sql, first) is not ("ATTACH" or "DETACH"))
        {
            return null;
        }

        var match = Statement.Match(sql);
        if (!match.Success)
        {
            throw new FormatException("Invalid database attachment statement.");
        }

        var alias = match.Groups["alias"].Value;
        ValidateAlias(alias);
        var path = match.Groups["path"];
        return new(alias, path.Success ? path.Value.Replace("''", "'", StringComparison.Ordinal) : null, match.Groups["mode"].Value.Equals("READ_ONLY", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Rejects malformed or reserved catalog names.</summary>
    /// <param name="alias">Local catalog name.</param>
    /// <exception cref="ArgumentException">Invalid or reserved alias.</exception>
    internal static void ValidateAlias(string alias)
    {
        if (!Identifier.IsMatch(alias) || alias.ToUpperInvariant() is "MAIN" or "TEMP" or "REACTIVEDB" or "INFORMATION_SCHEMA" or "PG_CATALOG")
        {
            throw new ArgumentException("Invalid attachment alias.", nameof(alias));
        }
    }
}
