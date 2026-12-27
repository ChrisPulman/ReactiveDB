// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;

namespace ReactiveDB.Shell;

/// <summary>Validated dot-command arguments.</summary>
internal sealed partial class ShellSession
{
    /// <summary>Help syntax with literal substring matching.</summary>
    private static readonly string[] HelpLines =
    [
        ".help [PATTERN] - literal substring matching",
        ".open [--readonly] PATH", ".databases", ".tables [PATTERN]", ".schema [PATTERN]",
        ".mode MODE [TABLE]", ".headers on|off", ".separator TEXT [ROW]", ".nullvalue TEXT",
        ".output FILE|stdout", ".once FILE|stdout - SQL failure retains target; a result consumes it before opening",
        ".read FILE - maximum depth 16, canonical-path cycles rejected",
        ".import --csv|--json|--jsonlines FILE TABLE [--create --schema SQL|--append]",
        ".import options: --header|--no-header --skip N --delimiter CHAR --nullvalue TEXT --reject-limit N",
        ".timer on|off", ".echo on|off", ".bail on|off", ".print TEXT", ".prompt MAIN CONTINUATION",
        ".width N...", ".maxrows N", ".backup FILE", ".restore FILE - memory session only, save using .backup",
        ".diagnostics FILE - counters, settings and log events without statement text, names or values",
        ".quit [CODE]", ".exit [CODE]"
    ];

    /// <summary>Supported output-mode names.</summary>
    private static readonly string[] Modes = ["box", "table", "column", "line", "list", "csv", "tabs", "json", "jsonlines", "markdown", "html", "insert", "trash"];

    /// <summary>Checks a result-mode name.</summary>
    /// <param name="mode">Requested mode.</param>
    /// <returns>Whether the mode is supported.</returns>
    private static bool IsMode(string mode) => Array.IndexOf(Modes, mode) >= 0;

    /// <summary>Recognizes connection-level attachment commands.</summary>
    /// <param name="sql">Complete SQL text.</param>
    /// <returns>Whether the leading word is ATTACH or DETACH.</returns>
    private static bool IsAttachment(string sql)
    {
        var text = sql.AsSpan().TrimStart();
        var separator = text.IndexOfAny(" \t\r\n;");
        var verb = separator < 0 ? text : text[..separator];
        return verb.Equals("ATTACH", StringComparison.OrdinalIgnoreCase) || verb.Equals("DETACH", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Applies a literal substring filter to a metadata record.</summary>
    /// <param name="row">Metadata record.</param>
    /// <param name="values">Optional pattern argument.</param>
    /// <returns>Whether the record matches.</returns>
    private static bool Matches(IReadOnlyDictionary<string, object?> row, string[] values)
    {
        if (values.Length == 0)
        {
            return true;
        }

        foreach (var value in row.Values)
        {
            if (Convert.ToString(value, CultureInfo.InvariantCulture)!.Contains(values[0], StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Reads exactly one command argument.</summary>
    /// <param name="values">Decoded command arguments.</param>
    /// <returns>The sole argument.</returns>
    /// <exception cref="FormatException">The argument count differs from one.</exception>
    private static string One(string[] values) => values.Length == 1 ? values[0] : throw new FormatException("Expected one argument.");

    /// <summary>Reads one boolean toggle.</summary>
    /// <param name="values">Decoded command arguments.</param>
    /// <returns>Whether the toggle is enabled.</returns>
    /// <exception cref="FormatException">The argument differs from on or off.</exception>
    private static bool Toggle(string[] values) => One(values) switch
    {
        "on" => true,
        "off" => false,
        _ => throw new FormatException("Expected on or off.")
    };

    /// <summary>Reads a nonnegative integer argument.</summary>
    /// <param name="value">Decimal argument.</param>
    /// <returns>The parsed integer.</returns>
    /// <exception cref="FormatException">The value is not a nonnegative integer.</exception>
    private static int ParseNonnegative(string value) =>
        int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var number)
            ? number
            : throw new FormatException("Expected a nonnegative integer.");
}
