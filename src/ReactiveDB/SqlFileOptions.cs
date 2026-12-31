// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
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
internal sealed partial record SqlFileOptions(string[] Paths, string? Filename, bool HivePartitioning, bool UnionByName, bool Header, bool AllVarchar, char Delimiter)
{
    /// <summary>Default bounded CSV sample row count.</summary>
    private const int DefaultSampleSize = 256;

    /// <summary>One SQL string literal with doubled-quote escapes.</summary>
    private static readonly Regex Literal = new(@"\A'(?:[^']|'')*'\z", RegexOptions.NonBacktracking | RegexOptions.CultureInvariant);

    /// <summary>One validated CSV column entry retaining its two quoted literals.</summary>
    private static readonly Regex ColumnEntry = new(
        @"\A\s*(?<name>'(?:[^']|'')*')\s*:\s*(?<type>'(?:[^']|'')*')\s*\z",
        RegexOptions.NonBacktracking | RegexOptions.CultureInvariant);

    /// <summary>Gets the CSV quote character.</summary>
    internal char Quote { get; init; } = '"';

    /// <summary>Gets the CSV escape character, defaulting to the configured quote.</summary>
    internal char? Escape { get; init; }

    /// <summary>Gets the text representing SQL null.</summary>
    internal string NullString { get; init; } = string.Empty;

    /// <summary>Gets the number of initial CSV records to skip.</summary>
    internal int Skip { get; init; }

    /// <summary>Gets the inference sample size, or minus one for the entire file.</summary>
    internal int SampleSize { get; init; } = DefaultSampleSize;

    /// <summary>Gets a value indicating whether the query names the inference sample size.</summary>
    internal bool HasSampleSize { get; init; }

    /// <summary>Gets whether the call explicitly supplies any named reader option, including default-valued options.</summary>
    internal bool HasNamedOptions { get; init; }

    /// <summary>Gets whether missing trailing CSV fields are padded with null.</summary>
    internal bool NullPadding { get; init; }

    /// <summary>Gets whether malformed CSV records may be rejected instead of failing.</summary>
    internal bool IgnoreErrors { get; init; }

    /// <summary>Gets the allowed rejection count, with zero indicating no limit.</summary>
    internal long RejectsLimit { get; init; }

    /// <summary>Gets a value indicating whether rejected records are stored in the session.</summary>
    internal bool StoreRejects { get; init; }

    /// <summary>Gets explicit CSV column names and type declarations, if supplied.</summary>
    internal Dictionary<string, string>? Columns { get; init; }

    /// <summary>Gets the declared types of Hive partition columns, if supplied.</summary>
    internal Dictionary<string, SqlColumn>? HiveTypes { get; init; }

    /// <summary>Gets whether any CSV-specific setting was explicitly supplied.</summary>
    internal bool HasCsvOptions { get; init; }

    /// <summary>Gets the explicit text compression name.</summary>
    internal string? Compression { get; init; }

    /// <summary>Gets the opaque name of a host-registered Parquet encryption profile.</summary>
    internal string? EncryptionConfig { get; init; }

    /// <summary>Gets the optional decoded text size limit.</summary>
    internal long? MaxDecodedBytes { get; init; }

    /// <summary>Gets whether JSON settings were explicitly requested.</summary>
    internal bool HasJsonOptions { get; init; }

    /// <summary>Gets the JSON parser depth bound, limited to 256 levels for safety.</summary>
    internal int MaximumDepth { get; init; } = JsonReadLimits.DefaultDepth;

    /// <summary>Gets the maximum UTF-8 bytes retained for each JSON value.</summary>
    internal int MaximumObjectSize { get; init; } = JsonReadLimits.DefaultObjectBytes;

    /// <summary>Gets the distinct nested field threshold for map inference; defaults preserve JSON values.</summary>
    internal int MapInferenceThreshold { get; init; } = int.MaxValue;

    /// <summary>Gets the minimum average nested field appearance before map inference.</summary>
    internal double FieldAppearanceThreshold { get; init; }

    /// <summary>Gets the schema captured before reopening a forward-only CSV stream.</summary>
    internal string?[]? DecodedTypes { get; init; }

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

        var result = new SqlFileOptions(ReadPaths(parts[0]), null, false, false, true, false, ',') { HasNamedOptions = parts.Length > 1 };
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
            if (!seen.Add(key is "SEP" or "DELIMITER" ? "DELIM" : key))
            {
                throw new FormatException("Duplicate file option.");
            }

            result = Apply(result, key, parts[index][(assignment + 1)..].Trim());
        }

        return Complete(result, seen);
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
        "ENCRYPTION_CONFIG" => options with { EncryptionConfig = Unquote(value) },
        "COMPRESSION" => options with { Compression = Unquote(value) },
        "MAX_DECODED_BYTES" => options with { MaxDecodedBytes = Integer(value, 1, long.MaxValue) },
        "FILENAME" => options with { Filename = FilenameOption(value) },
        "HIVE_PARTITIONING" => options with { HivePartitioning = Boolean(value) },
        "HIVE_TYPES" => options with { HiveTypes = ReadPartitionTypes(value) },
        "UNION_BY_NAME" => options with { UnionByName = Boolean(value) },
        _ => ApplyJson(options, key, value),
    };

    /// <summary>Binds structural JSON options before trying the CSV option families.</summary>
    /// <param name="options">Previously parsed settings.</param>
    /// <param name="key">Normalized option name.</param>
    /// <param name="value">Option literal.</param>
    /// <returns>Updated settings.</returns>
    private static SqlFileOptions ApplyJson(SqlFileOptions options, string key, string value) => key switch
    {
        "MAXIMUM_DEPTH" => options with { HasJsonOptions = true, MaximumDepth = (int)Integer(value, 1, JsonReadLimits.MaximumDepth) },
        "MAXIMUM_OBJECT_SIZE" => options with { HasJsonOptions = true, MaximumObjectSize = (int)Integer(value, 1, int.MaxValue) },
        "MAP_INFERENCE_THRESHOLD" => options with { HasJsonOptions = true, MapInferenceThreshold = value == "-1" ? int.MaxValue : (int)Integer(value, 0, int.MaxValue) },
        "FIELD_APPEARANCE_THRESHOLD" => options with { HasJsonOptions = true, FieldAppearanceThreshold = Appearance(value) },
        _ => ApplyCsv(options, key, value),
    };

    /// <summary>Reads a finite fraction controlling sparse object inference.</summary>
    /// <param name="value">Invariant numeric fraction.</param>
    /// <returns>A fraction between zero and one.</returns>
    /// <exception cref="FormatException">The fraction is invalid.</exception>
    private static double Appearance(string value) => double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var result) && double.IsFinite(result) && result is >= 0 and <= 1
        ? result
        : throw new FormatException("field_appearance_threshold must be between zero and one.");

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
        "DELIM" or "SEP" or "DELIMITER" => options with { Delimiter = Character(value), HasCsvOptions = true },
        _ => ApplyExtendedCsv(options, key, value),
    };

    /// <summary>Applies CSV dialect, sampling and rejection options.</summary>
    /// <param name="options">Previously parsed settings.</param>
    /// <param name="key">Normalized option name.</param>
    /// <param name="value">Literal option value.</param>
    /// <returns>Updated CSV reader settings.</returns>
    /// <exception cref="FormatException">The option or value is invalid.</exception>
    private static SqlFileOptions ApplyExtendedCsv(SqlFileOptions options, string key, string value) => key switch
    {
        "QUOTE" => options with { Quote = Character(value), HasCsvOptions = true },
        "ESCAPE" => options with { Escape = Character(value), HasCsvOptions = true },
        "NULLSTR" => options with { NullString = Unquote(value), HasCsvOptions = true },
        "SKIP" => options with { Skip = (int)Integer(value, 0, int.MaxValue), HasCsvOptions = true },
        "SAMPLE_SIZE" => options with { SampleSize = Sample(value), HasSampleSize = true },
        _ => ApplyRecovery(options, key, value),
    };

    /// <summary>Applies CSV recovery settings.</summary>
    /// <param name="options">Previously parsed settings.</param>
    /// <param name="key">Normalized option name.</param>
    /// <param name="value">Literal option value.</param>
    /// <returns>Updated CSV settings.</returns>
    /// <exception cref="FormatException">The option or value is invalid.</exception>
    private static SqlFileOptions ApplyRecovery(SqlFileOptions options, string key, string value) => key switch
    {
        "NULL_PADDING" => options with { NullPadding = Boolean(value), HasCsvOptions = true },
        "IGNORE_ERRORS" => options with { IgnoreErrors = Boolean(value), HasCsvOptions = true },
        "REJECTS_LIMIT" => options with { RejectsLimit = Integer(value, 0, long.MaxValue), HasCsvOptions = true },
        "STORE_REJECTS" => options with { StoreRejects = Boolean(value), HasCsvOptions = true },
        _ => ApplySchema(options, key, value),
    };

    /// <summary>Reads a strictly integral, unquoted invariant option.</summary>
    /// <param name="value">Literal option text.</param>
    /// <param name="minimum">Inclusive minimum.</param>
    /// <param name="maximum">Inclusive maximum.</param>
    /// <returns>The validated integer.</returns>
    /// <exception cref="FormatException">The integer syntax or range is invalid.</exception>
    private static long Integer(string value, long minimum, long maximum)
    {
        if (!long.TryParse(value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var result) || result < minimum || result > maximum)
        {
            throw new FormatException("Expected an integer file option within the supported range.");
        }

        return result;
    }

    /// <summary>Reads a positive sample size or minus one for full-file sampling.</summary>
    /// <param name="value">Unquoted integer text.</param>
    /// <returns>The validated sample size.</returns>
    /// <exception cref="FormatException">The sample size is invalid.</exception>
    private static int Sample(string value)
    {
        var sample = (int)Integer(value, -1, int.MaxValue);
        return sample == 0 ? throw new FormatException("The sample size must be positive or minus one.") : sample;
    }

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

    /// <summary>Validates the declared types of partition columns.</summary>
    /// <param name="value">Map of quoted names to quoted type declarations.</param>
    /// <returns>Case-insensitive type conversions.</returns>
    /// <exception cref="FormatException">The map or a declaration is invalid.</exception>
    private static Dictionary<string, SqlColumn> ReadPartitionTypes(string value)
    {
        var result = new Dictionary<string, SqlColumn>(StringComparer.OrdinalIgnoreCase);
        foreach (var (name, type) in ReadColumns(value))
        {
            result.Add(name, new($"value {type}", [], []));
        }

        return result;
    }

    /// <summary>Decodes a quoted SQL literal.</summary>
    /// <param name="value">Literal spelling.</param>
    /// <returns>Decoded text.</returns>
    /// <exception cref="FormatException">The value is not a quoted literal.</exception>
    private static string Unquote(string value) => Literal.IsMatch(value) ? SqlStringLiteral.Read(value) : throw new FormatException("Expected a quoted file option.");
}
