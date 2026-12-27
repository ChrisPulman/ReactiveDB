// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.RegularExpressions;

namespace ReactiveDB;

/// <summary>Resolves named windows within a single query block.</summary>
internal static class SqlWindowNames
{
    /// <summary>A single definition with its parenthesized body.</summary>
    private static readonly Regex Definition = new(
        @"\A(?<name>\w+)\s+AS\s*\((?<body>[\s\S]*)\)\z",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking,
        TimeSpan.FromSeconds(1));

    /// <summary>Optional inherited name before additions to a specification.</summary>
    private static readonly Regex Reference = new(
        @"\A(?<name>\w+)(?:\s+(?<extra>[\s\S]+))?\z",
        RegexOptions.CultureInvariant | RegexOptions.NonBacktracking,
        TimeSpan.FromSeconds(1));

    /// <summary>Reads definitions from left to right and expands inherited specifications once.</summary>
    /// <param name="clause">WINDOW clause contents.</param>
    /// <returns>Query-local window names, or null if absent.</returns>
    /// <exception cref="FormatException">Malformed or duplicate definition.</exception>
    internal static Dictionary<string, string>? Parse(string clause)
    {
        if (clause.Length == 0)
        {
            return null;
        }

        var definitions = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var part in SqlGrammar.Split(clause))
        {
            var match = Definition.Match(part);
            if (!match.Success || SqlNesting.Close(part, match.Groups["body"].Index) != part.Length - 1)
            {
                throw new FormatException("Expected a window name followed by AS (specification).");
            }

            var body = Expand(match.Groups["body"].Value.Trim(), definitions);
            if (!definitions.TryAdd(match.Groups["name"].Value, body))
            {
                throw new FormatException("Duplicate window name.");
            }
        }

        return definitions;
    }

    /// <summary>Resolves either a direct name or an inline window specification.</summary>
    /// <param name="call">Projection match.</param>
    /// <param name="definitions">Scope of the current query.</param>
    /// <returns>Specification used to share window execution.</returns>
    internal static string Resolve(Match call, Dictionary<string, string>? definitions)
    {
        var reference = call.Groups["named"];
        return reference.Success ? Lookup(reference.Value, definitions) : Expand(call.Groups["spec"].Value.Trim(), definitions);
    }

    /// <summary>Extends a previously defined partition or ordering.</summary>
    /// <param name="body">Parenthesized contents.</param>
    /// <param name="definitions">Previously declared windows.</param>
    /// <returns>Expanded specification.</returns>
    /// <exception cref="FormatException">Attempt to override an inherited specification.</exception>
    private static string Expand(string body, Dictionary<string, string>? definitions)
    {
        if (definitions is null || body.Length == 0)
        {
            return body;
        }

        var match = Reference.Match(body);
        var name = match.Groups["name"].Value;
        if (IsClause(name))
        {
            return body;
        }

        var inherited = Lookup(name, definitions);
        var extra = match.Groups["extra"].Value;
        var unframed = inherited;
        _ = SqlWindowBounds.Parse(ref unframed);
        if (unframed != inherited || extra.StartsWith("PARTITION", StringComparison.OrdinalIgnoreCase))
        {
            throw new FormatException("Cannot copy a framed window or replace its partition.");
        }

        if (extra.StartsWith("ORDER", StringComparison.OrdinalIgnoreCase) && SqlGrammar.SplitOrdering(ref unframed) is not null)
        {
            throw new FormatException("Cannot override the ordering of a named window.");
        }

        return $"{inherited} {extra}".Trim();
    }

    /// <summary>Identifies the beginning of a standalone specification.</summary>
    /// <param name="name">First token.</param>
    /// <returns>Whether the token is a clause keyword.</returns>
    private static bool IsClause(string name) => name.ToUpperInvariant() is "PARTITION" or "ORDER" or "ROWS" or "RANGE" or "GROUPS";

    /// <summary>Finds a previously defined window.</summary>
    /// <param name="name">Window identifier.</param>
    /// <param name="definitions">Available definitions.</param>
    /// <returns>Referenced specification.</returns>
    /// <exception cref="FormatException">Unknown window.</exception>
    private static string Lookup(string name, Dictionary<string, string>? definitions) =>
        definitions is not null && definitions.TryGetValue(name, out var value) ? value : throw new FormatException($"Unknown window '{SqlQuotedNames.Decode(name)}'.");
}
