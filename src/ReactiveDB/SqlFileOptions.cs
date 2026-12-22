// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.RegularExpressions;

namespace ReactiveDB;

/// <summary>Literal paths and options for a SQL file reader.</summary>
/// <param name="Paths">Requested paths or patterns.</param>
/// <param name="Filename">Filename output column, or null when disabled.</param>
/// <param name="HivePartitioning">Whether to add Hive partition columns.</param>
/// <param name="UnionByName">Whether to align file columns by name.</param>
/// <param name="Header">Whether CSV input has a header.</param>
/// <param name="AllVarchar">Whether CSV columns use text types.</param>
/// <param name="Delimiter">CSV field delimiter.</param>
internal sealed record SqlFileOptions(string[] Paths, string? Filename, bool HivePartitioning, bool UnionByName, bool Header, bool AllVarchar, char Delimiter)
{
    /// <summary>One SQL string literal with doubled-quote escapes.</summary>
    private static readonly Regex Literal = new(@"\A'(?:[^']|'')*'\z", RegexOptions.NonBacktracking | RegexOptions.CultureInvariant);

    /// <summary>One validated CSV column entry retaining its two quoted literals.</summary>
    private static readonly Regex ColumnEntry = new(
        @"\A\s*(?<name>'(?:[^']|'')*')\s*:\s*(?<type>'(?:[^']|'')*')\s*\z",
        RegexOptions.NonBacktracking | RegexOptions.CultureInvariant,
        TimeSpan.FromSeconds(1));

    /// <summary>Gets explicit CSV column names and type declarations, if supplied.</summary>
    internal Dictionary<string, string>? Columns { get; init; }

    /// <summary>Gets whether any CSV-specific setting was explicitly supplied.</summary>
    internal bool HasCsvOptions { get; init; }

    /// <summary>Parses literal paths and named reader options.</summary>
    /// <param name="arguments">Text inside the reader call.</param>
    /// <param name="allowOptions">Whether named options may be supplied.</param>
    /// <returns>Validated reader settings.</returns>
    /// <exception cref="FormatException">An argument or option is invalid.</exception>
    internal static SqlFileOptions Parse(string arguments, bool allowOptions = true)
    {
        var parts = SqlGrammar.Split(arguments);
        if (!allowOptions && parts.Length > 1)
        {
            throw new FormatException("This file reader does not accept options.");
        }

        var result = new SqlFileOptions(ReadPaths(parts[0]), null, false, false, true, false, ',');
        var seen = new HashSet<string>(StringComparer.Ordinal);
        for (var index = 1; index < parts.Length; index++)
        {
            var assignment = parts[index].IndexOf('=');
            if (assignment < 0)
            {
                throw new FormatException("Expected a named file option.");
            }

            var nameEnd = assignment > 0 && parts[index][assignment - 1] == ':' ? assignment - 1 : assignment;
            var key = parts[index][..nameEnd].Trim().ToUpperInvariant();
            if (!seen.Add(key == "SEP" ? "DELIM" : key))
            {
                throw new FormatException("Duplicate file option.");
            }

            result = Apply(result, key, parts[index][(assignment + 1)..].Trim());
        }

        return result;
    }

    /// <summary>Reads one literal path or a nonempty list of literal paths.</summary>
    /// <param name="text">Path argument.</param>
    /// <returns>Decoded paths.</returns>
    /// <exception cref="FormatException">The path argument is invalid.</exception>
    private static string[] ReadPaths(string text)
    {
        text = text.Trim();
        var paths = text.StartsWith('[') && text.EndsWith(']') ? SqlGrammar.Split(text[1..^1]) : [text];
        for (var index = 0; index < paths.Length; index++)
        {
            paths[index] = Unquote(paths[index].Trim());
            if (paths[index].Length == 0)
            {
                throw new FormatException("File paths cannot be empty.");
            }
        }

        return paths;
    }

    /// <summary>Applies one validated named setting.</summary>
    /// <param name="options">Previously parsed settings.</param>
    /// <param name="key">Uppercase option name.</param>
    /// <param name="value">Literal option value.</param>
    /// <returns>Updated settings.</returns>
    /// <exception cref="FormatException">The name or value is invalid.</exception>
    private static SqlFileOptions Apply(SqlFileOptions options, string key, string value) => key switch
    {
        "FILENAME" => options with { Filename = FilenameOption(value) },
        "HIVE_PARTITIONING" => options with { HivePartitioning = Boolean(value) },
        "UNION_BY_NAME" => options with { UnionByName = Boolean(value) },
        _ => ApplyCsv(options, key, value),
    };

    /// <summary>Applies an option specific to delimited text.</summary>
    /// <param name="options">Previously parsed settings.</param>
    /// <param name="key">Normalized option name.</param>
    /// <param name="value">Option value.</param>
    /// <returns>Settings for a delimited file reader.</returns>
    /// <exception cref="FormatException">The option is unknown.</exception>
    private static SqlFileOptions ApplyCsv(SqlFileOptions options, string key, string value) => key switch
    {
        "HEADER" => options with { Header = Boolean(value), HasCsvOptions = true },
        "ALL_VARCHAR" => options with { AllVarchar = Boolean(value), HasCsvOptions = true },
        "COLUMNS" => options with { Columns = ReadColumns(value), HasCsvOptions = true },
        "DELIM" or "SEP" => options with { Delimiter = Character(value), HasCsvOptions = true },
        _ => throw new FormatException("Unknown file reader option."),
    };

    /// <summary>Reads a Boolean literal.</summary>
    /// <param name="value">Option value.</param>
    /// <returns>Decoded Boolean.</returns>
    /// <exception cref="FormatException">The value is not a Boolean literal.</exception>
    private static bool Boolean(string value) => bool.TryParse(value, out var result) ? result : throw new FormatException("Expected a Boolean file option.");

    /// <summary>Reads the filename flag or a custom column name.</summary>
    /// <param name="value">Option value.</param>
    /// <returns>Column name or null.</returns>
    /// <exception cref="FormatException">The value is invalid.</exception>
    private static string? FilenameOption(string value)
    {
        if (bool.TryParse(value, out var enabled))
        {
            return enabled ? "filename" : null;
        }

        var name = Unquote(value);
        return name.Length == 0 ? throw new FormatException("Filename column cannot be empty.") : name;
    }

    /// <summary>Reads a one-character delimiter.</summary>
    /// <param name="value">Quoted option value.</param>
    /// <returns>Delimiter character.</returns>
    /// <exception cref="FormatException">The value is not one character.</exception>
    private static char Character(string value) => Unquote(value) is [var character] ? character : throw new FormatException("Expected one CSV delimiter character.");

    /// <summary>Validates a CSV column map and retains its declared SQL type strings.</summary>
    /// <param name="value">Map of quoted names to quoted type declarations.</param>
    /// <returns>Case-insensitive declarations in source order.</returns>
    /// <exception cref="FormatException">The map or a declaration is invalid.</exception>
    private static Dictionary<string, string> ReadColumns(string value)
    {
        _ = CsvDeclaredColumns.Parse(value);
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in SqlGrammar.Split(value[1..^1]))
        {
            var match = ColumnEntry.Match(entry);
            result.Add(Unquote(match.Groups["name"].Value), Unquote(match.Groups["type"].Value).Trim());
        }

        return result;
    }

    /// <summary>Decodes a quoted SQL literal.</summary>
    /// <param name="value">Literal spelling.</param>
    /// <returns>Decoded text.</returns>
    /// <exception cref="FormatException">The value is not a quoted literal.</exception>
    private static string Unquote(string value) => Literal.IsMatch(value) ? SqlStringLiteral.Read(value) : throw new FormatException("Expected a quoted file option.");
}
