// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.RegularExpressions;

namespace ReactiveDB;

/// <summary>Describes an unbound reference from local columns to a catalog key.</summary>
/// <param name="Local">Child columns.</param>
/// <param name="Parent">Referenced table.</param>
/// <param name="Target">Explicit referenced columns or an empty list for the primary key.</param>
internal sealed record SqlReference(string[] Local, string Parent, string[] Target)
{
    /// <summary>Referenced table and optional column list.</summary>
    private const string Clause = @"REFERENCES\s+(?<parent>\w+)(?:\s*\(\s*(?<target>\w+(?:\s*,\s*\w+)*)\s*\))?";

    /// <summary>Standalone table constraint.</summary>
    private static readonly Regex Table = new(
        @"\AFOREIGN\s+KEY\s*\(\s*(?<local>\w+(?:\s*,\s*\w+)*)\s*\)\s*" + Clause + @"\z",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking,
        TimeSpan.FromSeconds(1));

    /// <summary>Inline constraint, possibly followed by other constraints.</summary>
    private static readonly Regex Inline = new(
        @"\A\s+" + Clause,
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking,
        TimeSpan.FromSeconds(1));

    /// <summary>Reads a table constraint.</summary>
    /// <param name="text">Complete declaration.</param>
    /// <param name="references">Destination.</param>
    /// <returns>Whether the declaration was consumed.</returns>
    internal static bool TryTable(string text, List<SqlReference> references)
    {
        var match = Table.Match(text);
        if (!match.Success)
        {
            return false;
        }

        references.Add(Parse(match, match.Groups["local"].Value.Split(',', StringSplitOptions.TrimEntries)));
        return true;
    }

    /// <summary>Consumes one reference on a column.</summary>
    /// <param name="text">Remaining constraints.</param>
    /// <param name="name">Declaring column.</param>
    /// <param name="references">Destination.</param>
    /// <returns>Whether a reference was consumed.</returns>
    internal static bool TryColumn(ref string text, string name, List<SqlReference> references)
    {
        var match = Inline.Match(text);
        if (!match.Success)
        {
            return false;
        }

        references.Add(Parse(match, [name]));
        text = text[match.Length..];
        return true;
    }

    /// <summary>Reads the common target syntax.</summary>
    /// <param name="match">Successfully parsed reference.</param>
    /// <param name="local">Child column names.</param>
    /// <returns>Unbound key declaration.</returns>
    private static SqlReference Parse(Match match, string[] local) =>
        new(local, match.Groups["parent"].Value, match.Groups["target"].Value.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries));
}
