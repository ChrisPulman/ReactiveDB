// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.RegularExpressions;

namespace ReactiveDB;

/// <summary>A persistent scalar or table SQL macro, expanded before binding.</summary>
/// <param name="Name">Macro name.</param>
/// <param name="Signatures">Validated overload signatures.</param>
/// <param name="Definition">Normalized creation statement stored in the catalog.</param>
internal sealed record SqlMacro(string Name, SqlMacroSignature[] Signatures, string Definition)
{
    /// <summary>Macro creation and removal.</summary>
    private static readonly Regex Statement = new(
        @"\A\s*(?:CREATE\s+(?:OR\s+(?<replace>REPLACE)\s+)?(?:(?<temporary>TEMP(?:ORARY)?)\s+)?(?:MACRO|FUNCTION)\s+(?:IF\s+NOT\s+(?<preserve>EXISTS)\s+)?(?<name>\w+)"
        + @"\s*(?<body>\((?:[^;']|'(?:[^']|'')*')*?)"
        + @"|DROP\s+(?:(?<temporary>TEMP(?:ORARY)?)\s+)?(?:MACRO|FUNCTION)\s+(?:TABLE\s+)?(?:IF\s+(?<optional>EXISTS)\s+)?(?<name>\w+))\s*;?\s*\z",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking,
        TimeSpan.FromSeconds(1));

    /// <summary>Gets whether the signatures produce a relation.</summary>
    internal bool Table => Signatures[0].Table;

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
        Match(definition) is { } match && match.Groups["body"].Success && !match.Groups["temporary"].Success ? Create(match) : throw new FormatException("Expected a macro definition.");

    /// <summary>Validates a parsed creation statement.</summary>
    /// <param name="match">Creation statement.</param>
    /// <returns>Macro definition.</returns>
    /// <exception cref="FormatException">The signatures are invalid or ambiguous.</exception>
    internal static SqlMacro Create(Match match)
    {
        var name = match.Groups["name"].Value;
        var declarations = SqlMacroSyntax.Split(match.Groups["body"].Value, declarations: true);
        var signatures = new SqlMacroSignature[declarations.Length];
        for (var i = 0; i < signatures.Length; i++)
        {
            signatures[i] = SqlMacroDeclaration.Parse(name, declarations[i]);
            declarations[i] = SqlMacroDeclaration.Format(signatures[i]);
            if (signatures[i].Table != signatures[0].Table)
            {
                throw new FormatException($"Macro '{name}' cannot mix scalar and table signatures.");
            }

            for (var j = 0; j < i; j++)
            {
                if (signatures[i].Required <= signatures[j].Parameters.Length && signatures[j].Required <= signatures[i].Parameters.Length)
                {
                    throw new FormatException($"Macro '{name}' has overlapping signature argument counts.");
                }
            }
        }

        return new(name, signatures, $"CREATE MACRO {name}{string.Join(", ", declarations)}");
    }
}
