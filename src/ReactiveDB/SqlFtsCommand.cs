// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.RegularExpressions;

namespace ReactiveDB;

/// <summary>A validated full-text index command.</summary>
/// <param name="Table">Target table identifier.</param>
/// <param name="Definition">Index definition, or null for removal.</param>
/// <param name="Overwrite">Whether to replace an existing index.</param>
/// <param name="StopwordTable">Optional relation to snapshot at index creation.</param>
internal sealed record SqlFtsCommand(string Table, SqlFtsDefinition? Definition, bool Overwrite, string? StopwordTable = null)
{
    /// <summary>Inline stopword option name.</summary>
    private const string InlineWords = "stopwords";

    /// <summary>Recognizes full-text pragma prefixes.</summary>
    private static readonly Regex Probe = new(
        @"\A\s*PRAGMA\s+(?:create_fts_index|drop_fts_index)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);

    /// <summary>Bounds a single full-text command.</summary>
    private static readonly Regex Grammar = new(
        @"\A\s*PRAGMA\s+(?<action>create_fts_index|drop_fts_index)\s*\((?<args>[^()]*)\)\s*;?\s*\z",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);

    /// <summary>Recognizes quoted words of the main schema and the field wildcard.</summary>
    private static readonly Regex Identifier = new(@"\A'(?:[\w-[\u2040]]+|\*)'\z", RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);

    /// <summary>Parses a supported full-text pragma without consuming unrelated SQL.</summary>
    /// <param name="sql">Statement text.</param>
    /// <returns>A validated command, or null for unrelated SQL.</returns>
    /// <exception cref="ArgumentNullException">Input is null.</exception>
    /// <exception cref="FormatException">The command is malformed.</exception>
    internal static SqlFtsCommand? Parse(string sql)
    {
        ArgumentNullException.ThrowIfNull(sql);
        if (!sql.AsSpan().TrimStart().StartsWith("PRAGMA", StringComparison.OrdinalIgnoreCase) || !Probe.IsMatch(sql))
        {
            return null;
        }

        var match = Grammar.Match(sql);
        if (!match.Success)
        {
            throw new FormatException("Invalid full-text index command.");
        }

        var args = match.Groups["args"].Value.Split(',');
        var table = ReadIdentifier(args[0], false);
        if (match.Groups["action"].Value.Equals("drop_fts_index", StringComparison.OrdinalIgnoreCase))
        {
            if (args.Length != 1)
            {
                throw new FormatException("Invalid full-text index removal.");
            }

            return new(table, null, false);
        }

        return ParseCreate(table, args);
    }

    /// <summary>Builds an index definition from create arguments.</summary>
    /// <param name="table">Validated target table.</param>
    /// <param name="args">Comma-separated arguments.</param>
    /// <returns>The validated create command.</returns>
    /// <exception cref="FormatException">Arguments are invalid.</exception>
    private static SqlFtsCommand ParseCreate(string table, string[] args)
    {
        const int firstField = 2;
        if (args.Length <= firstField)
        {
            throw new FormatException("Full-text indexes require a key and fields.");
        }

        var key = ReadIdentifier(args[1], false);
        var fields = new List<string>();
        var options = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        for (var index = firstField; index < args.Length; index++)
        {
            ReadArgument(args[index], fields, options);
        }

        if (fields.Count == 0 || (fields.Contains("*") && fields.Count != 1))
        {
            throw new FormatException("Invalid full-text index fields.");
        }

        var definition = CreateDefinition(key, fields, options);
        string? source = null;
        if (options.TryGetValue("stopwords_table", out var relation))
        {
            if (options.ContainsKey(InlineWords))
            {
                throw new FormatException("Specify either stopwords or stopwords_table.");
            }

            source = ReadIdentifier(relation, false);
        }

        return new(table, definition, options.TryGetValue("overwrite", out var overwrite) && ReadBoolean(overwrite), source);
    }

    /// <summary>Constructs the definition from validated fields and option values.</summary>
    /// <param name="key">Document key column.</param>
    /// <param name="fields">Requested text fields.</param>
    /// <param name="options">Unique named option values.</param>
    /// <returns>The configured full-text definition.</returns>
    /// <exception cref="FormatException">An option value is invalid.</exception>
    private static SqlFtsDefinition CreateDefinition(string key, List<string> fields, Dictionary<string, string> options)
    {
        var lowerEnabled = !options.TryGetValue("lower", out var lower) || ReadBoolean(lower);
        var stripEnabled = !options.TryGetValue("strip_accents", out var strip) || ReadBoolean(strip);
        var selected = options.TryGetValue("stemmer", out var stemmer) ? ReadStemmer(stemmer) : "none";
        var stopwords = options.TryGetValue(InlineWords, out var words) ? ReadStopwords(words) : null;
        return new(key, fields.ToArray(), FullTextTokenizer.CurrentVersion, lowerEnabled, stripEnabled, selected == "porter", stopwords, selected is "swedish" or "norwegian" ? selected : null);
    }

    /// <summary>Reads one field or option argument.</summary>
    /// <param name="argument">Argument text.</param>
    /// <param name="fields">Fields in declared order.</param>
    /// <param name="options">Unique options.</param>
    /// <exception cref="FormatException">The argument is invalid.</exception>
    private static void ReadArgument(string argument, List<string> fields, Dictionary<string, string> options)
    {
        argument = argument.Trim();
        var equals = argument.IndexOf('=');
        if (equals < 0)
        {
            ReadField(argument, fields, options.Count);
            return;
        }

        var name = argument[..equals].Trim().ToLowerInvariant();
        var value = argument[(equals + 1)..].Trim();
        if (name is not ("overwrite" or "lower" or "strip_accents" or "stemmer" or InlineWords or "stopwords_table") || !options.TryAdd(name, value))
        {
            throw new FormatException("Invalid full-text index option.");
        }
    }

    /// <summary>Adds one field before any options and rejects duplicate names.</summary>
    /// <param name="argument">Quoted field argument.</param>
    /// <param name="fields">Fields in declared order.</param>
    /// <param name="optionCount">Number of options already read.</param>
    /// <exception cref="FormatException">The field is invalid, duplicated or out of order.</exception>
    private static void ReadField(string argument, List<string> fields, int optionCount)
    {
        if (optionCount != 0)
        {
            throw new FormatException("Fields must precede full-text options.");
        }

        var field = ReadIdentifier(argument, true);
        foreach (var existing in fields)
        {
            if (existing.Equals(field, StringComparison.OrdinalIgnoreCase))
            {
                throw new FormatException("Duplicate full-text field.");
            }
        }

        fields.Add(field);
    }

    /// <summary>Reads a bounded quoted identifier.</summary>
    /// <param name="text">Argument text.</param>
    /// <param name="wildcard">Whether a wildcard is accepted.</param>
    /// <returns>The unquoted identifier.</returns>
    /// <exception cref="FormatException">The identifier is invalid.</exception>
    private static string ReadIdentifier(string text, bool wildcard)
    {
        text = text.Trim();
        if (!Identifier.IsMatch(text) || (!wildcard && text == "'*'"))
        {
            throw new FormatException("Invalid full-text index identifier.");
        }

        return text[1..^1];
    }

    /// <summary>Reads a full-text boolean option.</summary>
    /// <param name="text">Option value.</param>
    /// <returns>The boolean value.</returns>
    /// <exception cref="FormatException">The value is invalid.</exception>
    private static bool ReadBoolean(string text) => text.ToLowerInvariant() switch
    {
        "1" or "true" => true,
        "0" or "false" => false,
        _ => throw new FormatException("Invalid full-text boolean option."),
    };

    /// <summary>Reads a quoted stemmer selection.</summary>
    /// <param name="text">Quoted option value.</param>
    /// <returns>The canonical analyzer selection.</returns>
    /// <exception cref="FormatException">The selection or quoting is invalid.</exception>
    private static string ReadStemmer(string text) => ReadQuoted(text).ToLowerInvariant() switch
    {
        "porter" or "none" or "swedish" or "norwegian" => ReadQuoted(text).ToLowerInvariant(),
        _ => throw new FormatException("Invalid full-text stemmer option."),
    };

    /// <summary>Parses a quoted stopword list and omits an empty list.</summary>
    /// <param name="text">Quoted stopword option.</param>
    /// <returns>Stopword entries or null when none were selected.</returns>
    /// <exception cref="FormatException">The quoting or a stopword is invalid.</exception>
    private static string[]? ReadStopwords(string text)
    {
        var words = FullTextStopwords.Parse(ReadQuoted(text));
        return words.Length == 0 ? null : words;
    }

    /// <summary>Extracts an option payload with exactly one pair of single quotes.</summary>
    /// <param name="text">Quoted option text.</param>
    /// <returns>Unquoted text.</returns>
    /// <exception cref="FormatException">The value is unquoted or contains an embedded quote.</exception>
    private static string ReadQuoted(string text)
    {
        const int quoteCount = 2;
        if (text.Length < quoteCount || text[0] != '\'' || text[^1] != '\'' || text.AsSpan(1, text.Length - quoteCount).Contains('\''))
        {
            throw new FormatException("Invalid quoted full-text index option.");
        }

        return text[1..^1];
    }
}
