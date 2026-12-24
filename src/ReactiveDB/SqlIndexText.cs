// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.RegularExpressions;

namespace ReactiveDB;

/// <summary>Binds deterministic text transformations to the exact text columns used by secondary indexes.</summary>
internal static class SqlIndexText
{
    /// <summary>One text function with a single identifier operand.</summary>
    internal const string Pattern = @"(?<function>(?:SQLITE_)?(?:LOWER|UPPER|[LR]?TRIM))\s*\(\s*(?<operand>\w+)\s*\)";

    /// <summary>Full match for a persisted or user-supplied key field.</summary>
    private static readonly Regex Field = new(
        @"\A" + Pattern + @"\z",
        RegexOptions.CultureInvariant | RegexOptions.NonBacktracking | RegexOptions.IgnoreCase,
        TimeSpan.FromSeconds(1));

    /// <summary>Resolves the source offset and records the text operation at its key ordinal.</summary>
    /// <param name="fields">Key declarations, normalized in place on a private copy.</param>
    /// <param name="layout">Current source columns.</param>
    /// <param name="positions">Source offsets in key order.</param>
    /// <returns>Functions by key ordinal, absent for an ordinary index.</returns>
    /// <exception cref="FormatException">A field is not a known column or supported text expression.</exception>
    internal static string?[]? Bind(string[] fields, SqlLayout layout, int[] positions)
    {
        string?[]? functions = null;
        for (var ordinal = 0; ordinal < fields.Length; ordinal++)
        {
            if (positions[ordinal] >= 0)
            {
                continue;
            }

            var match = Field.Match(fields[ordinal]);
            var offset = layout.Selectors.IndexOf(match.Groups["operand"].Value);
            if (offset < 0 || !layout.Columns[offset].Stores("VARCHAR"))
            {
                throw new FormatException("Expected an existing column or a text expression over text.");
            }

            positions[ordinal] = offset;
            functions ??= new string?[fields.Length];
            var function = match.Groups["function"].Value.ToUpperInvariant();
            functions[ordinal] = function;
            fields[ordinal] = $"{function}({layout.Columns[offset].Name})";
        }

        return functions;
    }

    /// <summary>Computes a non-null key with the matching scalar's text rules.</summary>
    /// <param name="function">Canonical text function.</param>
    /// <param name="text">Physical text value.</param>
    /// <returns>Normalized key.</returns>
    internal static string Apply(string function, string text) => function switch
    {
        "LOWER" => text.ToLowerInvariant(),
        "UPPER" => text.ToUpperInvariant(),
        "SQLITE_LOWER" or "SQLITE_UPPER" => SqliteGeneratedFunctions.AsciiCase(text, function == "SQLITE_UPPER"),
        _ => Trim(function, text),
    };

    /// <summary>Preserves the original dialect's default set of removable characters.</summary>
    /// <param name="function">Canonical trim function.</param>
    /// <param name="text">Physical text value.</param>
    /// <returns>Trimmed key.</returns>
    private static string Trim(string function, string text) => function switch
    {
        "SQLITE_TRIM" => text.Trim(' '),
        "SQLITE_LTRIM" => text.TrimStart(' '),
        "SQLITE_RTRIM" => text.TrimEnd(' '),
        _ => SqlTextTrim.Trim(text, null, function),
    };
}
