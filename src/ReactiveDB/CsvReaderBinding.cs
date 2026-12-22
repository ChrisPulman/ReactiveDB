// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text.RegularExpressions;

namespace ReactiveDB;

/// <summary>Explicit SQL reader settings for caller-owned CSV input.</summary>
[System.Diagnostics.DebuggerDisplay("{Sql}")]
internal sealed class CsvReaderBinding
{
    /// <summary>Single quoted SQL text, including escaped apostrophes.</summary>
    private static readonly Regex Literal = new(@"\A'(?:[^']|'')*'\z", RegexOptions.NonBacktracking | RegexOptions.CultureInvariant);

    /// <summary>Gets the statement bound to the input stream.</summary>
    internal required string Sql { get; init; }

    /// <summary>Gets the header override.</summary>
    internal bool? Header { get; private set; }

    /// <summary>Gets explicit typed columns.</summary>
    internal Dictionary<string, Func<string, object?>>? Columns { get; private set; }

    /// <summary>Gets whether malformed rows are skipped.</summary>
    internal bool IgnoreErrors { get; private set; }

    /// <summary>Gets whether short rows are padded with nulls.</summary>
    internal bool NullPadding { get; private set; }

    /// <summary>Gets the maximum number of reported rejects, or zero for no limit.</summary>
    internal long RejectsLimit { get; private set; }

    /// <summary>Gets or sets the optional field separator.</summary>
    private char? Separator { get; set; }

    /// <summary>Gets or sets the optional quotation mark.</summary>
    private char? Quote { get; set; }

    /// <summary>Gets or sets the unquoted null spelling.</summary>
    private string NullText { get; set; } = string.Empty;

    /// <summary>Replaces the reader with the only authorized stream and binds named arguments.</summary>
    /// <param name="sql">Query text.</param>
    /// <param name="match">Reader call through its opening parenthesis.</param>
    /// <returns>Statement and validated option values.</returns>
    /// <exception cref="FormatException">The input or options are invalid.</exception>
    internal static CsvReaderBinding Parse(string sql, Match match)
    {
        if (!match.Success)
        {
            throw new FormatException("Expected a CSV reader over 'input'.");
        }

        var start = match.Index + match.Length;
        var close = SqlNesting.Close(sql, start);
        var arguments = SqlGrammar.Split(sql[start..close]);
        if (arguments[0] != "'input'")
        {
            throw new FormatException("CSV queries accept only the supplied input reader.");
        }

        var result = new CsvReaderBinding { Sql = string.Concat(sql.AsSpan(0, match.Index), "FROM input", sql.AsSpan(close + 1)) };
        var seen = new HashSet<string>(StringComparer.Ordinal);
        for (var index = 1; index < arguments.Length; index++)
        {
            var argument = arguments[index];
            var separator = argument.IndexOf('=');
            if (separator < 0)
            {
                throw new FormatException("Expected a named CSV option.");
            }

            var key = argument[..separator].Trim().ToUpperInvariant();
            if (!seen.Add(key == "SEP" ? "DELIM" : key))
            {
                throw new FormatException("Duplicate CSV option.");
            }

            result.Apply(key, argument[(separator + 1)..].Trim());
        }

        return result;
    }

    /// <summary>Applies explicit settings over inferred defaults.</summary>
    /// <param name="defaults">Detected dialect.</param>
    /// <returns>Effective dialect.</returns>
    internal CsvOptions Dialect(CsvOptions defaults) => new(Separator ?? defaults.Delimiter, Quote ?? defaults.Quote, NullText);

    /// <summary>Decodes a SQL literal.</summary>
    /// <param name="text">Argument.</param>
    /// <returns>Unescaped text.</returns>
    /// <exception cref="FormatException">A quoted value was expected.</exception>
    private static string Unquote(string text) => Literal.IsMatch(text)
        ? text[1..^1].Replace("''", "'", StringComparison.Ordinal)
        : throw new FormatException("Expected a quoted CSV option.");

    /// <summary>Decodes a one-character SQL literal.</summary>
    /// <param name="text">Argument.</param>
    /// <returns>Single character.</returns>
    /// <exception cref="FormatException">The value is not a single character.</exception>
    private static char Character(string text) => Unquote(text) is [var character]
        ? character
        : throw new FormatException("Expected one CSV syntax character.");

    /// <summary>Applies one checked setting.</summary>
    /// <param name="key">Normalized name.</param>
    /// <param name="value">Option text.</param>
    /// <exception cref="FormatException">Invalid option.</exception>
    private void Apply(string key, string value)
    {
        switch (key)
        {
            case "HEADER":
            {
                Header = bool.TryParse(value, out var header) ? header : throw new FormatException("Invalid CSV header flag.");
                break;
            }

            case "IGNORE_ERRORS":
            {
                IgnoreErrors = bool.TryParse(value, out var ignoreErrors) ? ignoreErrors : throw new FormatException("Invalid CSV ignore_errors flag.");
                break;
            }

            case "NULL_PADDING":
            {
                NullPadding = bool.TryParse(value, out var nullPadding) ? nullPadding : throw new FormatException("Invalid CSV null_padding flag.");
                break;
            }

            case "REJECTS_LIMIT":
            {
                RejectsLimit = !value.AsSpan().ContainsAnyExceptInRange('0', '9') && long.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var limit)
                    ? limit
                    : throw new FormatException("Invalid CSV rejects_limit.");
                break;
            }

            case "DELIM" or "SEP":
            {
                Separator = Character(value);
                break;
            }

            case "QUOTE":
            {
                Quote = Character(value);
                break;
            }

            case "NULLSTR":
            {
                NullText = Unquote(value);
                break;
            }

            case "COLUMNS":
            {
                Columns = CsvDeclaredColumns.Parse(value);
                break;
            }

            default:
                throw new FormatException("Unknown CSV reader option.");
        }
    }
}
