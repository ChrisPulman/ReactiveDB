// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.RegularExpressions;

namespace ReactiveDB;

/// <summary>A validated full-text index command.</summary>
/// <param name="Table">Target table identifier.</param>
/// <param name="Definition">Index definition, or null for removal.</param>
/// <param name="Overwrite">Whether to replace an existing index.</param>
internal sealed record SqlFtsCommand(string Table, SqlFtsDefinition? Definition, bool Overwrite)
{
    /// <summary>Recognizes full-text pragma prefixes.</summary>
    private static readonly Regex Probe = new(
        @"\A\s*PRAGMA\s+(?:create_fts_index|drop_fts_index)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking,
        TimeSpan.FromSeconds(1));

    /// <summary>Bounds a single full-text command.</summary>
    private static readonly Regex Grammar = new(
        @"\A\s*PRAGMA\s+(?<action>create_fts_index|drop_fts_index)\s*\((?<args>[^()]*)\)\s*;?\s*\z",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking,
        TimeSpan.FromSeconds(1));

    /// <summary>Recognizes quoted simple identifiers and the field wildcard.</summary>
    private static readonly Regex Identifier = new(@"\A'(?:[A-Za-z_][A-Za-z0-9_]*|\*)'\z", RegexOptions.CultureInvariant | RegexOptions.NonBacktracking, TimeSpan.FromSeconds(1));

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
        var options = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        for (var index = firstField; index < args.Length; index++)
        {
            ReadArgument(args[index], fields, options);
        }

        if (fields.Count == 0 || (fields.Contains("*") && fields.Count != 1))
        {
            throw new FormatException("Invalid full-text index fields.");
        }

        var lowerEnabled = !options.TryGetValue("lower", out var lower) || lower;
        var stripEnabled = !options.TryGetValue("strip_accents", out var strip) || strip;
        var definition = new SqlFtsDefinition(key, fields.ToArray(), FullTextTokenizer.CurrentVersion, lowerEnabled, stripEnabled);
        return new(table, definition, options.TryGetValue("overwrite", out var overwrite) && overwrite);
    }

    /// <summary>Reads one field or option argument.</summary>
    /// <param name="argument">Argument text.</param>
    /// <param name="fields">Fields in declared order.</param>
    /// <param name="options">Unique options.</param>
    /// <exception cref="FormatException">The argument is invalid.</exception>
    private static void ReadArgument(string argument, List<string> fields, Dictionary<string, bool> options)
    {
        argument = argument.Trim();
        var equals = argument.IndexOf('=');
        if (equals < 0)
        {
            if (options.Count != 0)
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
            return;
        }

        var name = argument[..equals].Trim().ToLowerInvariant();
        var value = argument[(equals + 1)..].Trim();
        if (name is not ("overwrite" or "lower" or "strip_accents") || !options.TryAdd(name, ReadBoolean(value)))
        {
            throw new FormatException("Invalid full-text index option.");
        }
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
}
