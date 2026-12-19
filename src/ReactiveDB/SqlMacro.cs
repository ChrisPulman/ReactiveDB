// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.RegularExpressions;

namespace ReactiveDB;

/// <summary>A persistent scalar or table SQL macro, expanded by token substitution before binding.</summary>
/// <param name="Name">Macro name.</param>
/// <param name="Parameters">Positional parameter names.</param>
/// <param name="Table">Whether the body is a query used as a relation.</param>
/// <param name="Body">Expression or query text.</param>
/// <param name="Definition">Normalized creation statement stored in the catalog.</param>
internal sealed record SqlMacro(string Name, string[] Parameters, bool Table, string Body, string Definition)
{
    /// <summary>Macro creation and removal.</summary>
    private static readonly Regex Statement = new(
        @"\A\s*(?:CREATE\s+(?:OR\s+(?<replace>REPLACE)\s+)?(?:MACRO|FUNCTION)\s+(?:IF\s+NOT\s+(?<preserve>EXISTS)\s+)?(?<name>\w+)"
        + @"\s*\(\s*(?<parameters>\w+(?:\s*,\s*\w+)*)?\s*\)\s+AS\s+(?:(?<table>TABLE)\s+)?(?<body>(?:[^\s;']|'(?:[^']|'')*')(?:[^;']|'(?:[^']|'')*')*?)"
        + @"|DROP\s+(?:MACRO|FUNCTION)\s+(?:TABLE\s+)?(?:IF\s+(?<optional>EXISTS)\s+)?(?<name>\w+))\s*;?\s*\z",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking,
        TimeSpan.FromSeconds(1));

    /// <summary>Recognizes a macro statement.</summary>
    /// <param name="sql">Statement text.</param>
    /// <returns>Parsed statement, or null for another statement.</returns>
    internal static Match? Match(string sql)
    {
        var text = sql.AsSpan().TrimStart();
        if (!text.StartsWith("CREATE", StringComparison.OrdinalIgnoreCase) && !text.StartsWith("DROP", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var match = Statement.Match(sql);
        return match.Success ? match : null;
    }

    /// <summary>Restores a stored definition.</summary>
    /// <param name="definition">Creation statement.</param>
    /// <returns>Validated macro.</returns>
    /// <exception cref="FormatException">The text is not a macro definition.</exception>
    internal static SqlMacro Parse(string definition) =>
        Match(definition) is { } match && match.Groups["body"].Success ? Create(match) : throw new FormatException("Expected a macro definition.");

    /// <summary>Validates a parsed creation statement.</summary>
    /// <param name="match">Creation statement.</param>
    /// <returns>Macro definition.</returns>
    /// <exception cref="FormatException">Duplicate parameters or direct recursion.</exception>
    internal static SqlMacro Create(Match match)
    {
        var name = match.Groups["name"].Value;
        var parameters = match.Groups["parameters"].Success ? match.Groups["parameters"].Value.Split(',', StringSplitOptions.TrimEntries) : [];
        if (new HashSet<string>(parameters, StringComparer.OrdinalIgnoreCase).Count != parameters.Length)
        {
            throw new FormatException($"Macro '{name}' has duplicate parameter names.");
        }

        var table = match.Groups["table"].Success;
        var body = match.Groups["body"].Value.TrimEnd();
        var macro = new SqlMacro(name, parameters, table, body, $"CREATE MACRO {name}({string.Join(", ", parameters)}) AS {(table ? "TABLE " : string.Empty)}{body}");
        return SqlMacroExpander.Calls(body, name) ? throw new FormatException($"Macro '{name}' cannot call itself.") : macro;
    }
}
