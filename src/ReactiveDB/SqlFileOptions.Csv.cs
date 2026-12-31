// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Column overrides, comments, date layouts and dialect detection for CSV readers.</summary>
internal sealed partial record SqlFileOptions
{
    /// <summary>Gets the execution observer for masked input diagnostics.</summary>
    internal Action<FileDiagnostic>? Rejected { get; init; }

    /// <summary>Gets the declared types of selected columns, if supplied.</summary>
    internal Dictionary<string, SqlColumn>? Types { get; init; }

    /// <summary>Gets the ordered output names that replace the header, if supplied.</summary>
    internal string[]? Names { get; init; }

    /// <summary>Gets the columns in which the null marker is text.</summary>
    internal string[] ForceNotNull { get; init; } = [];

    /// <summary>Gets the character that starts a comment, if supplied.</summary>
    internal char? Comment { get; init; }

    /// <summary>Gets the layout of DATE columns, if supplied.</summary>
    internal SqlDateLayout? DateFormat { get; init; }

    /// <summary>Gets the layout of timestamp columns, if supplied.</summary>
    internal SqlDateLayout? TimestampFormat { get; init; }

    /// <summary>Gets a value indicating whether settings that the query does not name are detected from a sample.</summary>
    internal bool AutoDetect { get; init; }

    /// <summary>Gets the permitted inference types in deterministic selection order.</summary>
    internal string[]? AutoTypeCandidates { get; init; }

    /// <summary>Gets whether quoted null spellings are interpreted as null.</summary>
    internal bool AllowQuotedNulls { get; init; }

    /// <summary>Gets a value indicating whether the query names the header setting.</summary>
    internal bool HasHeader { get; init; }

    /// <summary>Gets a value indicating whether the query names the delimiter.</summary>
    internal bool HasDelimiter { get; init; }

    /// <summary>Gets a value indicating whether the query names the quote.</summary>
    internal bool HasQuote { get; init; }

    /// <summary>Checks option combinations and records which settings the query names.</summary>
    /// <param name="options">Parsed settings.</param>
    /// <param name="seen">Normalized option names.</param>
    /// <returns>Complete settings.</returns>
    /// <exception cref="FormatException">Options contradict each other.</exception>
    private static SqlFileOptions Complete(SqlFileOptions options, HashSet<string> seen)
    {
        if (options.Columns is not null && (options.Names is not null || options.Types is not null))
        {
            throw new FormatException("The columns option already declares every name and type. Remove names and types.");
        }

        if (options.StoreRejects && !options.IgnoreErrors)
        {
            throw new FormatException("The store_rejects option requires ignore_errors=true.");
        }

        return options with { HasHeader = seen.Contains("HEADER"), HasDelimiter = seen.Contains("DELIM"), HasQuote = seen.Contains("QUOTE") };
    }

    /// <summary>Applies CSV column names, types and null rules.</summary>
    /// <param name="options">Previously parsed settings.</param>
    /// <param name="key">Normalized option name.</param>
    /// <param name="value">Literal option value.</param>
    /// <returns>Updated CSV settings.</returns>
    /// <exception cref="FormatException">The option or value is invalid.</exception>
    private static SqlFileOptions ApplySchema(SqlFileOptions options, string key, string value) => key switch
    {
        "TYPES" => options with { Types = ReadPartitionTypes(value), HasCsvOptions = true },
        "NAMES" => options with { Names = ReadNames(value), HasCsvOptions = true },
        "FORCE_NOT_NULL" => options with { ForceNotNull = ReadNames(value), HasCsvOptions = true },
        "AUTO_TYPE_CANDIDATES" => options with { AutoTypeCandidates = ReadCandidates(value), HasCsvOptions = true },
        "ALLOW_QUOTED_NULLS" => options with { AllowQuotedNulls = Boolean(value), HasCsvOptions = true },
        _ => ApplyDetection(options, key, value),
    };

    /// <summary>Applies CSV comments, date layouts and dialect detection.</summary>
    /// <param name="options">Previously parsed settings.</param>
    /// <param name="key">Normalized option name.</param>
    /// <param name="value">Literal option value.</param>
    /// <returns>Updated CSV settings.</returns>
    /// <exception cref="FormatException">The option or value is invalid.</exception>
    private static SqlFileOptions ApplyDetection(SqlFileOptions options, string key, string value) => key switch
    {
        "COMMENT" => options with { Comment = Character(value), HasCsvOptions = true },
        "DATEFORMAT" => options with { DateFormat = new(Unquote(value)), HasCsvOptions = true },
        "TIMESTAMPFORMAT" => options with { TimestampFormat = new(Unquote(value)), HasCsvOptions = true },
        "AUTO_DETECT" => options with { AutoDetect = Boolean(value), HasCsvOptions = true },
        _ => throw new FormatException("Unknown file reader option."),
    };

    /// <summary>Reads a nonempty list of unique column names.</summary>
    /// <param name="value">List of quoted names.</param>
    /// <returns>Names in source order.</returns>
    /// <exception cref="FormatException">The list is malformed, or a name is empty or repeated.</exception>
    private static string[] ReadNames(string value)
    {
        if (!value.StartsWith('[') || !value.EndsWith(']'))
        {
            throw new FormatException("Expected a list of quoted column names.");
        }

        var names = SqlGrammar.Split(value[1..^1]);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (var index = 0; index < names.Length; index++)
        {
            names[index] = Unquote(names[index]);
            if (string.IsNullOrWhiteSpace(names[index]) || names[index].Contains('\0') || !seen.Add(names[index]))
            {
                throw new FormatException($"Invalid or duplicate column name '{names[index]}'.");
            }
        }

        return names;
    }

    /// <summary>Validates supported inference types and applies the published narrowness order.</summary>
    /// <param name="value">SQL list of type names.</param>
    /// <returns>Ordered candidate names.</returns>
    /// <exception cref="FormatException">A candidate is unsupported or the list is empty.</exception>
    private static string[] ReadCandidates(string value)
    {
        var names = Array.ConvertAll(ReadNames(value), static name => name.ToUpperInvariant());
        string[] order = ["BOOLEAN", "BIGINT", "DOUBLE", "DATE", "TIME", "TIMESTAMP", "VARCHAR"];
        if (names.Length == 0 || Array.Exists(names, name => !order.Contains(name, StringComparer.Ordinal)))
        {
            throw new FormatException("CSV inference candidates must be BOOLEAN, BIGINT, DOUBLE, DATE, TIME, TIMESTAMP or VARCHAR.");
        }

        return Array.FindAll(order, name => names.Contains(name, StringComparer.Ordinal));
    }
}
