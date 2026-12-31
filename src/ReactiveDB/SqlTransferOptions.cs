// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Frozen;
using System.Globalization;
using System.Text.RegularExpressions;

namespace ReactiveDB;

/// <summary>Validated options for one COPY or EXPORT DATABASE statement.</summary>
internal sealed class SqlTransferOptions
{
    /// <summary>Options accepted by COPY TO.</summary>
    internal const string CopyTo = "FORMAT HEADER DELIMITER QUOTE ESCAPE NULL ARRAY COMPRESSION COMPRESSION_LEVEL PAGE_SIZE PAGE_VERSION "
        + "OVERWRITE APPEND PARTITION_BY ENCRYPTION_CONFIG FORCE_QUOTE NEWLINE DATEFORMAT TIMESTAMPFORMAT ENCODING RETURN_FILES";

    /// <summary>Options accepted by COPY FROM.</summary>
    internal const string CopyFrom = "FORMAT HEADER DELIMITER QUOTE ESCAPE NULL ENCRYPTION_CONFIG IGNORE_ERRORS STORE_REJECTS REJECTS_LIMIT";

    /// <summary>Options accepted by EXPORT DATABASE.</summary>
    internal const string Export = "FORMAT";

    /// <summary>Default decoded text byte budget per input file.</summary>
    internal const long DefaultDecodedBytes = 1024L * 1024 * 1024;

    /// <summary>Maximum bytes of one JSON record that COPY reads.</summary>
    private const int DefaultRecordBytes = 16 * 1024 * 1024;

    /// <summary>Maximum bytes of one JSON record in an export, below the longest text that the runtime can hold.</summary>
    private const int MaxImportRecordBytes = 1_000_000_000;

    /// <summary>Options accepted by COPY FROM including stream transport controls.</summary>
    private const string InputOptions = $"{CopyFrom} COMPRESSION MAX_DECODED_BYTES";

    /// <summary>Compression option name.</summary>
    private const string CompressionKey = "COMPRESSION";

    /// <summary>Partition list option.</summary>
    private const string PartitionKey = "PARTITION_BY";

    /// <summary>Partition column identifier.</summary>
    private static readonly Regex Identifier = new(
        "\\A(?:[A-Za-z_][A-Za-z_0-9]*|\"(?:[^\"]|\"\")+\")\\z",
        RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);

    /// <summary>One option name with an optional quoted or bare value.</summary>
    private static readonly Regex Item = new(
        "\\A\\s*(?<name>[A-Za-z_]+)(?:\\s+(?<value>'(?:[^']|'')*'|[\\w.+-]+|\\((?:[^()\"]|\"(?:[^\"]|\"\")*\")*\\)))?\\s*\\z",
        RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);

    /// <summary>Parquet codec names, case-insensitive.</summary>
    private static readonly FrozenDictionary<string, ParquetCompression> Codecs = new Dictionary<string, ParquetCompression>(StringComparer.OrdinalIgnoreCase)
    {
        ["uncompressed"] = ParquetCompression.Uncompressed,
        ["none"] = ParquetCompression.Uncompressed,
        ["snappy"] = ParquetCompression.Snappy,
        ["gzip"] = ParquetCompression.Gzip,
        ["brotli"] = ParquetCompression.Brotli,
        ["lz4"] = ParquetCompression.Lz4Raw,
        ["lz4_raw"] = ParquetCompression.Lz4Raw,
        ["zstd"] = ParquetCompression.Zstandard,
        ["zstandard"] = ParquetCompression.Zstandard,
    }.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);

    /// <summary>Gets the text stream codec, or null to infer it from the path.</summary>
    internal ParquetCompression? TextCompression { get; private init; }

    /// <summary>Gets the maximum decoded CSV or JSON input bytes.</summary>
    internal long MaxDecodedBytes { get; private init; } = DefaultDecodedBytes;

    /// <summary>Gets the maximum bytes of one JSON record.</summary>
    internal int MaxJsonRecordBytes { get; private init; } = DefaultRecordBytes;

    /// <summary>Gets whether recoverable CSV records are omitted.</summary>
    internal bool IgnoreErrors { get; private init; }

    /// <summary>Gets whether omitted records are retained in the session reject tables.</summary>
    internal bool StoreRejects { get; private init; }

    /// <summary>Gets the maximum rejected records, with zero indicating no limit.</summary>
    internal long RejectsLimit { get; private init; }

    /// <summary>Gets or sets the session reject recorder for this statement.</summary>
    internal SqlRejectQuery? Rejects { get; set; }

    /// <summary>Gets or sets rejected records across input files.</summary>
    internal long Rejected { get; set; }

    /// <summary>Gets or sets the source position currently offered to the atomic insert.</summary>
    internal (string File, long Record, long Line)? CurrentInput { get; set; }

    /// <summary>Gets the data format.</summary>
    internal SqlTransferFormat Format { get; private init; }

    /// <summary>Gets a value indicating whether CSV has a header record.</summary>
    internal bool Header { get; private init; } = true;

    /// <summary>Gets the CSV dialect.</summary>
    internal CsvOptions Csv { get; private init; } = CsvOptions.Default;

    /// <summary>Gets the optional CSV date format.</summary>
    internal string? DateFormat { get; private init; }

    /// <summary>Gets the optional CSV timestamp format.</summary>
    internal string? TimestampFormat { get; private init; }

    /// <summary>Gets the CSV output encoding.</summary>
    internal System.Text.Encoding Encoding { get; private init; } = new System.Text.UTF8Encoding(false, true);

    /// <summary>Gets a value indicating whether JSON output is one array instead of JSON Lines.</summary>
    internal bool Array { get; private init; }

    /// <summary>Gets the Parquet page codec.</summary>
    internal ParquetCompression Compression { get; private init; }

    /// <summary>Gets the validated Parquet writer page settings.</summary>
    internal ParquetWriteOptions ParquetPages { get; private init; } = new();

    /// <summary>Gets the opaque host profile name.</summary>
    internal string? EncryptionConfig { get; private init; }

    /// <summary>Gets the resolved input capability.</summary>
    internal ParquetEncryptionReadOptions? ReadEncryption { get; private set; }

    /// <summary>Gets the resolved output capability.</summary>
    internal ParquetEncryptionWriteOptions? WriteEncryption { get; private set; }

    /// <summary>Gets a value indicating whether an existing destination is replaced.</summary>
    internal bool Overwrite { get; private init; }

    /// <summary>Gets a value indicating whether new files are added to a directory.</summary>
    internal bool Append { get; private init; }

    /// <summary>Gets whether COPY reports each published file.</summary>
    internal bool ReturnFiles { get; private init; }

    /// <summary>Gets the ordered partition column names.</summary>
    internal string[] PartitionBy { get; private init; } = [];

    /// <summary>Creates default options for a known format.</summary>
    /// <param name="format">Data format.</param>
    /// <returns>Default options.</returns>
    internal static SqlTransferOptions For(SqlTransferFormat format) => new() { Format = format };

    /// <summary>Creates the options for the data files of an export, which can hold every value that a table can.</summary>
    /// <param name="format">Data format.</param>
    /// <returns>Import options.</returns>
    internal static SqlTransferOptions ForImport(SqlTransferFormat format) => new() { Format = format, MaxJsonRecordBytes = MaxImportRecordBytes };

    /// <summary>Parses and validates an option list before any data is read or written.</summary>
    /// <param name="text">Text between the option parentheses.</param>
    /// <param name="path">Destination or source used for format inference, or null to default to CSV.</param>
    /// <param name="allowed">Space-separated names accepted by the statement.</param>
    /// <returns>Validated options.</returns>
    /// <exception cref="FormatException">An option is unknown, repeated, malformed or invalid for the format.</exception>
    internal static SqlTransferOptions Parse(string text, string? path, string allowed)
    {
        var input = allowed == CopyFrom;
        var values = Read(text, input ? InputOptions : allowed);
        var directory = values.ContainsKey(PartitionKey) || (values.TryGetValue("APPEND", out var append) && Boolean(append));
        var format = values.Remove("FORMAT", out var named) ? ParseFormat(named) : Infer(directory && !Path.HasExtension(path) ? null : path);
        if (input)
        {
            ValidateInput(values, format);
        }

        return Create(values, format);
    }

    /// <summary>Parses COPY FROM options for validated, expanded input paths.</summary>
    /// <param name="text">Text between the option parentheses.</param>
    /// <param name="paths">Nonempty array of validated input paths in transfer order.</param>
    /// <returns>Validated options shared by all inputs.</returns>
    /// <exception cref="FormatException">Options are invalid or inferred input formats differ.</exception>
    internal static SqlTransferOptions ParseInputs(string text, string[] paths)
    {
        var values = Read(text, InputOptions);
        SqlTransferFormat format;
        if (values.Remove("FORMAT", out var named))
        {
            format = ParseFormat(named);
        }
        else
        {
            format = Infer(paths[0]);
            for (var index = 1; index < paths.Length; index++)
            {
                if (Infer(paths[index]) != format)
                {
                    throw new FormatException("Input files have different inferred formats. Specify FORMAT csv, json or parquet.");
                }
            }
        }

        ValidateInput(values, format);
        return Create(values, format);
    }

    /// <summary>Gets the conventional file extension for a format.</summary>
    /// <param name="format">Data format.</param>
    /// <returns>Extension including the dot.</returns>
    internal static string Extension(SqlTransferFormat format) => format switch
    {
        SqlTransferFormat.Csv => ".csv",
        SqlTransferFormat.Json => ".json",
        _ => ".parquet",
    };

    /// <summary>Parses a format name.</summary>
    /// <param name="name">Format text.</param>
    /// <returns>Data format.</returns>
    /// <exception cref="FormatException">Unknown format.</exception>
    internal static SqlTransferFormat ParseFormat(string name) => name.ToUpperInvariant() switch
    {
        "CSV" => SqlTransferFormat.Csv,
        "JSON" => SqlTransferFormat.Json,
        "PARQUET" => SqlTransferFormat.Parquet,
        _ => throw new FormatException("Unsupported FORMAT. Supported formats: csv, json, parquet."),
    };

    /// <summary>Captures the encryption capability before file access or query consumption.</summary>
    /// <param name="session">Owning database session.</param>
    /// <param name="input">Whether COPY reads an input.</param>
    internal void BindEncryption(SqlSession session, bool input)
    {
        if (input)
        {
            ReadEncryption = session.ParquetReadEncryption(EncryptionConfig);
        }
        else
        {
            WriteEncryption = session.ParquetWriteEncryption(EncryptionConfig);
        }
    }

    /// <summary>Validates remaining options for the selected format.</summary>
    /// <param name="values">Options after removing FORMAT.</param>
    /// <param name="format">Selected data format.</param>
    /// <returns>Validated options.</returns>
    /// <exception cref="FormatException">The selected options conflict.</exception>
    private static SqlTransferOptions Create(Dictionary<string, string> values, SqlTransferFormat format)
    {
        var pages = ParquetPageOptions(values, format);
        var encryption = EncryptionProfile(values, format);
        var append = values.Remove("APPEND", out var appendText) && Boolean(appendText);
        var overwrite = values.Remove("OVERWRITE", out var overwriteText) && Boolean(overwriteText);
        if (append && overwrite)
        {
            throw new FormatException("APPEND and OVERWRITE cannot both be true.");
        }

        var (ignore, store) = Recovery(values, format);

        return new()
        {
            Format = format,
            IgnoreErrors = ignore,
            StoreRejects = store,
            RejectsLimit = RejectLimit(values, format),
            ParquetPages = pages,
            EncryptionConfig = encryption,
            Header = Flag(values, "HEADER", SqlTransferFormat.Csv, format, true),
            Csv = CreateCsv(values, format),
            DateFormat = CsvLayout(values, "DATEFORMAT", format),
            TimestampFormat = CsvLayout(values, "TIMESTAMPFORMAT", format),
            Encoding = CsvEncoding(values, format),
            Array = Flag(values, "ARRAY", SqlTransferFormat.Json, format, false),
            TextCompression = format == SqlTransferFormat.Parquet ? null : SqlTextCompression.Parse(values.GetValueOrDefault(CompressionKey)),
            MaxDecodedBytes = DecodedLimit(values),
            Compression = values.Remove(CompressionKey, out var codec) && format == SqlTransferFormat.Parquet ? ParseCodec(codec, format) : ParquetCompression.Uncompressed,
            Overwrite = overwrite,
            Append = append,
            ReturnFiles = values.Remove("RETURN_FILES", out var returnFiles) && Boolean(returnFiles),
            PartitionBy = values.Remove(PartitionKey, out var partition) ? Partitions(partition) : [],
        };
    }

    /// <summary>Validates Parquet-only page controls before a destination is opened.</summary>
    /// <param name="values">Parsed settings.</param>
    /// <param name="format">Selected format.</param>
    /// <returns>Validated page options.</returns>
    /// <exception cref="FormatException">A page control is invalid.</exception>
    private static ParquetWriteOptions ParquetPageOptions(Dictionary<string, string> values, SqlTransferFormat format)
    {
        var size = ParquetPageNumber(values, "PAGE_SIZE", format);
        var version = ParquetPageNumber(values, "PAGE_VERSION", format);
        var level = ParquetPageNumber(values, "COMPRESSION_LEVEL", format);
        var options = new ParquetWriteOptions
        {
            PageSize = size ?? ParquetWriteLimits.Default.PageTarget,
            PageVersion = version ?? 1,
            CompressionLevel = level,
            Compression = format == SqlTransferFormat.Parquet && values.TryGetValue(CompressionKey, out var codec) ? ParseCodec(codec, format) : ParquetCompression.Uncompressed,
        };
        try
        {
            Parquet.WriteValidatePageOptions(options);
        }
        catch (ArgumentOutOfRangeException exception)
        {
            throw new FormatException("Invalid Parquet PAGE_SIZE, PAGE_VERSION or COMPRESSION_LEVEL.", exception);
        }

        return options;
    }

    /// <summary>Reads an optional integer Parquet output control.</summary>
    /// <param name="values">Parsed options.</param>
    /// <param name="name">Option name.</param>
    /// <param name="format">Selected format.</param>
    /// <returns>Selected integer, or null.</returns>
    /// <exception cref="FormatException">The option has the wrong format or value.</exception>
    private static int? ParquetPageNumber(Dictionary<string, string> values, string name, SqlTransferFormat format)
    {
        if (!values.Remove(name, out var text))
        {
            return null;
        }

        if (format != SqlTransferFormat.Parquet || !int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var number))
        {
            throw new FormatException($"{name} requires an integer and FORMAT PARQUET.");
        }

        return number;
    }

    /// <summary>Restricts named host encryption profiles to the Parquet format.</summary>
    /// <param name="values">Parsed settings.</param>
    /// <param name="format">Selected format.</param>
    /// <returns>The opaque profile name, or null.</returns>
    /// <exception cref="FormatException">Encryption was requested for another format.</exception>
    private static string? EncryptionProfile(Dictionary<string, string> values, SqlTransferFormat format)
    {
        var name = values.GetValueOrDefault("ENCRYPTION_CONFIG");
        if (name is not null && format != SqlTransferFormat.Parquet)
        {
            throw new FormatException("ENCRYPTION_CONFIG applies only to Parquet transfers.");
        }

        return name;
    }

    /// <summary>Validates and decodes partition identifiers.</summary>
    /// <param name="text">Parenthesized identifier list.</param>
    /// <returns>Ordered decoded identifiers.</returns>
    /// <exception cref="FormatException">The list is malformed or repeats a name.</exception>
    private static string[] Partitions(string text)
    {
        if (!text.StartsWith('('))
        {
            throw new FormatException("PARTITION_BY requires a parenthesized identifier list.");
        }

        var names = Split(text[1..^1]);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (names.Count == 0)
        {
            throw new FormatException("PARTITION_BY requires at least one column.");
        }

        for (var index = 0; index < names.Count; index++)
        {
            var name = names[index].Trim();
            if (!Identifier.IsMatch(name))
            {
                throw new FormatException("PARTITION_BY requires column identifiers.");
            }

            name = name.StartsWith('"') ? name[1..^1].Replace("\"\"", "\"", StringComparison.Ordinal) : name;
            if (!seen.Add(name))
            {
                throw new FormatException($"Partition column '{SqlQuotedNames.Decode(name)}' is repeated.");
            }

            names[index] = name;
        }

        return names.ToArray();
    }

    /// <summary>Constructs the CSV dialect after resolving the final quote and escape characters.</summary>
    /// <param name="values">Remaining options.</param>
    /// <param name="format">Selected data format.</param>
    /// <returns>Validated CSV dialect.</returns>
    /// <exception cref="FormatException">Output settings are invalid.</exception>
    private static CsvOptions CreateCsv(Dictionary<string, string> values, SqlTransferFormat format)
    {
        var delimiter = Character(values, "DELIMITER", format, ',');
        var quote = Character(values, "QUOTE", format, '"');
        var escape = Character(values, "ESCAPE", format, quote);
        var dialect = CsvOptions.FromSql(delimiter, quote, NullMarker(values, format), escape);
        var force = Flag(values, "FORCE_QUOTE", SqlTransferFormat.Csv, format, false);
        var newline = CsvText(values, "NEWLINE", format) ?? "\n";
        try
        {
            return new(delimiter, quote, dialect.NullString, escape, force, newline);
        }
        catch (ArgumentException error)
        {
            throw new FormatException("Invalid CSV output options.", error);
        }
    }

    /// <summary>Reads an optional CSV output setting.</summary>
    /// <param name="values">Parsed options.</param>
    /// <param name="name">Option name.</param>
    /// <param name="format">Transfer format.</param>
    /// <returns>The explicit value or null.</returns>
    private static string? CsvText(Dictionary<string, string> values, string name, SqlTransferFormat format) =>
        values.Remove(name, out var text) ? Require(name, SqlTransferFormat.Csv, format, text) : null;

    /// <summary>Validates a SQL temporal layout before reading query rows.</summary>
    /// <param name="values">Parsed options.</param>
    /// <param name="name">Option name.</param>
    /// <param name="format">Transfer format.</param>
    /// <returns>The validated layout or null.</returns>
    private static string? CsvLayout(Dictionary<string, string> values, string name, SqlTransferFormat format)
    {
        var text = CsvText(values, name, format);
        if (text is not null)
        {
            _ = new SqlDateLayout(text);
        }

        return text;
    }

    /// <summary>Resolves a portable strict CSV output encoding without platform code pages.</summary>
    /// <param name="values">Parsed options.</param>
    /// <param name="format">Transfer format.</param>
    /// <returns>Output encoding.</returns>
    /// <exception cref="FormatException">The encoding is unsupported.</exception>
    private static System.Text.Encoding CsvEncoding(Dictionary<string, string> values, SqlTransferFormat format) =>
        CsvText(values, "ENCODING", format)?.ToUpperInvariant() switch
        {
            null or "UTF-8" or "UTF8" => new System.Text.UTF8Encoding(false, true),
            "UTF-16" or "UTF-16LE" => new System.Text.UnicodeEncoding(false, true, true),
            "UTF-16BE" => new System.Text.UnicodeEncoding(true, true, true),
            _ => throw new FormatException("Unsupported CSV ENCODING. Supported encodings: utf-8, utf-16, utf-16le, utf-16be."),
        };

    /// <summary>Reads option names and values, rejecting unknown and repeated names.</summary>
    /// <param name="text">Option list.</param>
    /// <param name="allowed">Space-separated names accepted by the statement.</param>
    /// <returns>Values by upper-case name; a bare flag is true.</returns>
    /// <exception cref="FormatException">An option is unknown, repeated or malformed.</exception>
    private static Dictionary<string, string> Read(string text, string allowed)
    {
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var item in Split(text))
        {
            var match = Item.Match(item.TrimEnd());
            if (!match.Success)
            {
                throw new FormatException("Malformed transfer option.");
            }

            var name = match.Groups["name"].Value.ToUpperInvariant() switch
            {
                "DELIM" or "SEP" => "DELIMITER",
                var other => other,
            };
            if (!$" {allowed} ".Contains($" {name} ", StringComparison.Ordinal))
            {
                throw new FormatException($"Unsupported option '{name}'. Supported options: {allowed.Replace(" ", ", ", StringComparison.Ordinal)}.");
            }

            var value = match.Groups["value"];
            if (!values.TryAdd(name, name == PartitionKey ? value.Value : Value(value)))
            {
                throw new FormatException($"Option '{name}' is repeated.");
            }
        }

        return values;
    }

    /// <summary>Unquotes an option value.</summary>
    /// <param name="value">Captured value.</param>
    /// <returns>Value text, or true for a bare flag.</returns>
    private static string Value(Group value)
    {
        if (!value.Success)
        {
            return "true";
        }

        return value.Value.StartsWith('\'') ? value.Value[1..^1].Replace("''", "'", StringComparison.Ordinal) : value.Value;
    }

    /// <summary>Splits options at commas outside quoted values.</summary>
    /// <param name="text">Option list.</param>
    /// <returns>Option items.</returns>
    private static List<string> Split(string text)
    {
        var items = new List<string>();
        if (string.IsNullOrWhiteSpace(text))
        {
            return items;
        }

        var start = 0;
        var quote = '\0';
        var nested = false;
        for (var index = 0; index < text.Length; index++)
        {
            var character = text[index];
            if (quote != '\0')
            {
                quote = character == quote ? '\0' : quote;
            }
            else if (character is '\'' or '"')
            {
                quote = character;
            }
            else if ("()".Contains(character))
            {
                nested = character == '(';
            }
            else if (character == ',' && !nested)
            {
                items.Add(text[start..index]);
                start = index + 1;
            }
        }

        items.Add(text[start..]);
        return items;
    }

    /// <summary>Infers the format from a file extension.</summary>
    /// <param name="path">Source or destination path, or null for a database export.</param>
    /// <returns>Data format.</returns>
    /// <exception cref="FormatException">The extension does not identify a format.</exception>
    private static SqlTransferFormat Infer(string? path) => Path.GetExtension(path is null ? null : SqlTextCompression.StripSuffix(path))?.ToUpperInvariant() switch
    {
        null or ".CSV" => SqlTransferFormat.Csv,
        ".JSON" or ".JSONL" or ".NDJSON" => SqlTransferFormat.Json,
        ".PARQUET" when path.AsSpan().EndsWith(".parquet", StringComparison.OrdinalIgnoreCase) => SqlTransferFormat.Parquet,
        _ => throw new FormatException("Cannot infer the transfer format from the file name. Specify FORMAT csv, json or parquet."),
    };

    /// <summary>Reads a Boolean option that applies to one format.</summary>
    /// <param name="values">Remaining options.</param>
    /// <param name="name">Option name.</param>
    /// <param name="owner">Format that accepts the option.</param>
    /// <param name="format">Selected format.</param>
    /// <param name="fallback">Default value.</param>
    /// <returns>Option value.</returns>
    private static bool Flag(Dictionary<string, string> values, string name, SqlTransferFormat owner, SqlTransferFormat format, bool fallback) =>
        values.Remove(name, out var text) ? Boolean(Require(name, owner, format, text)) : fallback;

    /// <summary>Reads a single-character CSV option.</summary>
    /// <param name="values">Remaining options.</param>
    /// <param name="name">Option name.</param>
    /// <param name="format">Selected format.</param>
    /// <param name="fallback">Default character.</param>
    /// <returns>Option character.</returns>
    /// <exception cref="FormatException">The value is not one character.</exception>
    private static char Character(Dictionary<string, string> values, string name, SqlTransferFormat format, char fallback)
    {
        if (!values.Remove(name, out var text))
        {
            return fallback;
        }

        return Require(name, SqlTransferFormat.Csv, format, text) is { Length: 1 } single
            ? single[0]
            : throw new FormatException($"Option '{name}' must be one character.");
    }

    /// <summary>Reads the CSV null representation.</summary>
    /// <param name="values">Remaining options.</param>
    /// <param name="format">Selected format.</param>
    /// <returns>Explicit marker or the default empty marker.</returns>
    private static string NullMarker(Dictionary<string, string> values, SqlTransferFormat format) =>
        values.Remove("NULL", out var text) ? Require("NULL", SqlTransferFormat.Csv, format, text) : string.Empty;

    /// <summary>Parses a Parquet codec name.</summary>
    /// <param name="name">Codec text.</param>
    /// <param name="format">Selected format.</param>
    /// <returns>Page codec.</returns>
    /// <exception cref="FormatException">Unknown codec.</exception>
    private static ParquetCompression ParseCodec(string name, SqlTransferFormat format) =>
        Codecs.TryGetValue(Require(CompressionKey, SqlTransferFormat.Parquet, format, name), out var codec)
            ? codec
            : throw new FormatException("Unsupported COMPRESSION. Supported codecs: uncompressed, snappy, gzip, brotli, lz4, zstd.");

    /// <summary>Rejects an option for a format that does not use it.</summary>
    /// <param name="name">Option name.</param>
    /// <param name="owner">Format that accepts the option.</param>
    /// <param name="format">Selected format.</param>
    /// <param name="text">Option value.</param>
    /// <returns>The value.</returns>
    /// <exception cref="FormatException">The option does not apply.</exception>
    private static string Require(string name, SqlTransferFormat owner, SqlTransferFormat format, string text) =>
        owner == format ? text : throw new FormatException($"Option '{name}' does not apply to FORMAT {format.ToString().ToUpperInvariant()}.");

    /// <summary>Rejects input-only options on Parquet transfers.</summary>
    /// <param name="values">Parsed transfer options.</param>
    /// <param name="format">Selected input format.</param>
    /// <exception cref="FormatException">A text input option is supplied for Parquet.</exception>
    private static void ValidateInput(Dictionary<string, string> values, SqlTransferFormat format)
    {
        if (format == SqlTransferFormat.Parquet && (values.ContainsKey(CompressionKey) || values.ContainsKey("MAX_DECODED_BYTES")))
        {
            throw new FormatException("Text input compression options do not apply to Parquet.");
        }
    }

    /// <summary>Reads a positive decoded text byte budget.</summary>
    /// <param name="values">Parsed transfer options.</param>
    /// <returns>The supplied budget or the default one-gibibyte limit.</returns>
    /// <exception cref="FormatException">The budget is invalid or the format is Parquet.</exception>
    private static long DecodedLimit(Dictionary<string, string> values)
    {
        if (!values.Remove("MAX_DECODED_BYTES", out var text))
        {
            return DefaultDecodedBytes;
        }

        if (!long.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var limit) || limit <= 0)
        {
            throw new FormatException("MAX_DECODED_BYTES requires a positive integer for CSV or JSON input.");
        }

        return limit;
    }

    /// <summary>Retains a bounded reject report by default when skipping is enabled.</summary>
    /// <param name="values">Input options.</param>
    /// <param name="format">Input format.</param>
    /// <returns>Recovery and storage flags.</returns>
    /// <exception cref="FormatException">Storage requires recovery.</exception>
    private static (bool Ignore, bool Store) Recovery(Dictionary<string, string> values, SqlTransferFormat format)
    {
        var ignore = RecoveryFlag(values, "IGNORE_ERRORS", format);
        var store = values.ContainsKey("STORE_REJECTS") ? RecoveryFlag(values, "STORE_REJECTS", format) : ignore;
        if (store && !ignore)
        {
            throw new FormatException("STORE_REJECTS requires IGNORE_ERRORS.");
        }

        return (ignore, store);
    }

    /// <summary>Reads a CSV or JSON recovery flag.</summary>
    /// <param name="values">Parsed settings.</param>
    /// <param name="name">Option name.</param>
    /// <param name="format">Input format.</param>
    /// <returns>Enabled state.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static bool RecoveryFlag(Dictionary<string, string> values, string name, SqlTransferFormat format) =>
        Flag(values, name, format == SqlTransferFormat.Json ? SqlTransferFormat.Json : SqlTransferFormat.Csv, format, false);

    /// <summary>Parses the maximum number of retained rejected records.</summary>
    /// <param name="values">Parsed settings.</param>
    /// <param name="format">Input format.</param>
    /// <returns>Nonnegative limit.</returns>
    /// <exception cref="FormatException">The limit is invalid or unsupported.</exception>
    private static long RejectLimit(Dictionary<string, string> values, SqlTransferFormat format)
    {
        if (!values.Remove("REJECTS_LIMIT", out var text))
        {
            return 0;
        }

        text = Require("REJECTS_LIMIT", format == SqlTransferFormat.Json ? SqlTransferFormat.Json : SqlTransferFormat.Csv, format, text);
        return long.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var limit) && limit >= 0
            ? limit
            : throw new FormatException("REJECTS_LIMIT requires a nonnegative integer.");
    }

    /// <summary>Parses a Boolean option value.</summary>
    /// <param name="text">Value text.</param>
    /// <returns>Parsed value.</returns>
    /// <exception cref="FormatException">The value is not true or false.</exception>
    private static bool Boolean(string text) => text.ToUpperInvariant() switch
    {
        "TRUE" => true,
        "FALSE" => false,
        _ => throw new FormatException("Boolean transfer options must be true or false."),
    };
}
