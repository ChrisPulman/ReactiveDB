// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.RegularExpressions;

namespace ReactiveDB;

/// <summary>Immutable connection-local selection of a catalog and schema.</summary>
/// <param name="catalog">Canonical catalog name.</param>
/// <param name="schema">Canonical schema name.</param>
/// <param name="database">Selected database handle.</param>
internal sealed class SqlCatalogSelection(string catalog, string schema, SqlAttachedDatabase database)
{
    /// <summary>One ordinary or escaped quoted identifier.</summary>
    private const string Identifier = """(?:\w+|"(?:[^"]|"")+")""";

    /// <summary>Complete USE command grammar.</summary>
    private static readonly Regex Command = new(
        @"\A\s*USE\s+(?<first>" + Identifier + @")(?:\s*\.\s*(?<second>" + Identifier + @"))?\s*;?\s*\z",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking,
        TimeSpan.FromSeconds(1));

    /// <summary>Gets the canonical catalog alias.</summary>
    internal string Catalog { get; } = catalog;

    /// <summary>Gets the canonical selected schema.</summary>
    internal string Schema { get; } = schema;

    /// <summary>Gets the selected database handle.</summary>
    internal SqlAttachedDatabase Database { get; } = database;

    /// <summary>Gets the selected schema search path.</summary>
    internal string[] Path { get; } = [schema];

    /// <summary>Parses a USE command without changing shared session state.</summary>
    /// <param name="sql">Statement text.</param>
    /// <param name="primary">Primary database handle.</param>
    /// <param name="bindings">Available attachment aliases.</param>
    /// <param name="current">Current local selection, or null for primary main.</param>
    /// <returns>New selection, or null for a different statement.</returns>
    /// <exception cref="FormatException">The USE syntax is malformed.</exception>
    /// <exception cref="KeyNotFoundException">A catalog or schema is unknown.</exception>
    internal static SqlCatalogSelection? Parse(string sql, SqlAttachedDatabase primary, Dictionary<string, SqlAttachedDatabase> bindings, SqlCatalogSelection? current)
    {
        sql = SqlComments.Normalize(sql);
        if (!IsUse(sql.AsSpan().TrimStart()))
        {
            return null;
        }

        var match = Command.Match(sql);
        if (!match.Success)
        {
            throw new FormatException("Expected USE catalog, schema or catalog.schema.");
        }

        var first = SqlIdentifier.Decode(match.Groups["first"].Value);
        var second = match.Groups["second"];
        var selected = CatalogNamed(first, primary, bindings);
        if (second.Success)
        {
            if (selected is null)
            {
                throw new KeyNotFoundException($"Unknown catalog '{first}'.");
            }

            return Select(selected.Catalog, SqlIdentifier.Decode(second.Value), selected.Database);
        }

        return selected ?? Select(current?.Catalog ?? SqlInformation.Catalog, first, current?.Database ?? primary);
    }

    /// <summary>Recognizes a complete USE keyword.</summary>
    /// <param name="text">Trimmed SQL.</param>
    /// <returns>Whether the statement starts with USE.</returns>
    private static bool IsUse(ReadOnlySpan<char> text) =>
        text.StartsWith("USE", StringComparison.OrdinalIgnoreCase)
        && (text.Length == "USE".Length || (!char.IsLetterOrDigit(text["USE".Length]) && text["USE".Length] != '_'));

    /// <summary>Resolves a catalog with attachment aliases taking precedence.</summary>
    /// <param name="name">Requested name.</param>
    /// <param name="primary">Primary handle.</param>
    /// <param name="bindings">Attached handles.</param>
    /// <returns>Main-schema selection or null for an unknown catalog.</returns>
    private static SqlCatalogSelection? CatalogNamed(string name, SqlAttachedDatabase primary, Dictionary<string, SqlAttachedDatabase> bindings)
    {
        foreach (var pair in bindings)
        {
            if (pair.Key.Equals(name, StringComparison.OrdinalIgnoreCase))
            {
                return new(pair.Key, SqlInformation.Schema, pair.Value);
            }
        }

        return name.Equals(SqlInformation.Catalog, StringComparison.OrdinalIgnoreCase)
            ? new(SqlInformation.Catalog, SqlInformation.Schema, primary)
            : null;
    }

    /// <summary>Validates and canonicalizes a schema inside a selected catalog.</summary>
    /// <param name="catalogName">Canonical catalog alias.</param>
    /// <param name="schemaName">Requested schema.</param>
    /// <param name="database">Selected handle.</param>
    /// <returns>Validated local selection.</returns>
    /// <exception cref="KeyNotFoundException">The schema does not exist.</exception>
    private static SqlCatalogSelection Select(string catalogName, string schemaName, SqlAttachedDatabase database)
    {
        if (schemaName.Equals(SqlInformation.Schema, StringComparison.OrdinalIgnoreCase))
        {
            return new(catalogName, SqlInformation.Schema, database);
        }

        foreach (var candidate in database.Current.Definitions.Schemas)
        {
            if (candidate.Equals(schemaName, StringComparison.OrdinalIgnoreCase))
            {
                return new(catalogName, candidate, database);
            }
        }

        throw new KeyNotFoundException($"Unknown schema '{schemaName}'.");
    }
}
