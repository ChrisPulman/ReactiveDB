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
    /// <summary>Optional schema and leaf identifiers, with plain or quoted word contents.</summary>
    private const string Identifier = "(?:(?:\"(?<schema>\\w+)\"|(?<schema>\\w+))\\s*\\.\\s*)?(?:\"(?<name>\\w+)\"|(?<name>\\w+))";

    /// <summary>Macro creation and removal.</summary>
    private static readonly Regex Statement = new(
        @"\A\s*(?:CREATE\s+(?:OR\s+(?<replace>REPLACE)\s+)?(?:(?<temporary>TEMP(?:ORARY)?)\s+)?"
        + @"(?:MACRO|FUNCTION)\s+(?:IF\s+NOT\s+(?<preserve>EXISTS)\s+)?" + Identifier
        + @"\s*(?<body>\((?:[^;']|'(?:[^']|'')*')*?)"
        + @"|DROP\s+(?:(?<temporary>TEMP(?:ORARY)?)\s+)?(?:MACRO|FUNCTION)\s+(?:TABLE\s+)?"
        + @"(?:IF\s+(?<optional>EXISTS)\s+)?" + Identifier + @")\s*;?\s*\z",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking,
        TimeSpan.FromSeconds(1));

    /// <summary>Gets whether the signatures produce a relation.</summary>
    internal bool Table => Signatures[0].Table;

    /// <summary>Recognizes a macro statement.</summary>
    /// <param name="sql">Statement text.</param>
    /// <returns>Parsed statement, or null for another statement.</returns>
    /// <exception cref="FormatException">An identifier contains the reserved catalog separator.</exception>
    internal static Match? Match(string sql)
    {
        var text = sql.AsSpan().TrimStart();
        if (!text.StartsWith("CREATE", StringComparison.OrdinalIgnoreCase) && !text.StartsWith("DROP", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var match = Statement.Match(sql.TrimEnd());
        if (match.Success && (match.Groups["schema"].Value.Contains(SqlSchemaNames.Separator) || match.Groups["name"].Value.Contains(SqlSchemaNames.Separator)))
        {
            throw new FormatException("Macro identifiers contain a reserved separator.");
        }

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
    /// <param name="schema">Resolved schema, or null to use the parsed qualifier.</param>
    /// <returns>Macro definition.</returns>
    /// <exception cref="FormatException">The signatures are invalid or ambiguous.</exception>
    internal static SqlMacro Create(Match match, string? schema = null)
    {
        var name = match.Groups["name"].Value;
        schema ??= match.Groups[nameof(schema)].Value;
        var qualified = Qualified(schema, name);
        var key = SqlSchemaNames.Key(schema.Length == 0 ? SqlInformation.Schema : schema, name);
        var declarations = SqlMacroSyntax.Split(match.Groups["body"].Value, declarations: true);
        var signatures = new SqlMacroSignature[declarations.Length];
        for (var i = 0; i < signatures.Length; i++)
        {
            signatures[i] = SqlMacroDeclaration.Parse(key, declarations[i]);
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

        return new(name, signatures, $"CREATE MACRO {qualified}{string.Join(", ", declarations)}");
    }

    /// <summary>Validates names and formats the persistent schema qualifier.</summary>
    /// <param name="schema">Resolved namespace.</param>
    /// <param name="name">Leaf identifier.</param>
    /// <returns>Canonical catalog display name.</returns>
    /// <exception cref="FormatException">An identifier contains a reserved separator.</exception>
    private static string Qualified(string schema, string name)
    {
        if (schema.Contains(SqlSchemaNames.Separator))
        {
            throw new FormatException("Macro identifiers contain a reserved separator.");
        }

        return schema.Length == 0
            || schema.Equals(SqlInformation.Schema, StringComparison.OrdinalIgnoreCase)
            || schema.Equals(SqlSchemaNames.Temporary, StringComparison.OrdinalIgnoreCase) ? name : $"{schema}.{name}";
    }
}
