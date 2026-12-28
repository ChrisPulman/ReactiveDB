// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.RegularExpressions;

namespace ReactiveDB;

/// <summary>Name resolution settings owned by one database handle.</summary>
/// <param name="owner">Connection that owns the expression bindings.</param>
/// <remarks>Settings apply immediately to later statements on the handle and are not undone by rollback.</remarks>
internal sealed partial class SqlSession(SqlConnectionRandom owner)
{
    /// <summary>Path used when no setting has been applied.</summary>
    private static readonly string[] DefaultPath = [SqlInformation.Schema];

    /// <summary>USE, SET and RESET forms for the schema search path.</summary>
    private static readonly Regex Statement = new(
        @"\A\s*(?:USE\s+(?<use>\w+(?:\s*\.\s*\w+)?)|SET\s+" + ScopePattern + @"(?<option>search_path|schema)\s*(?:=|TO\b)\s*(?<value>'(?:[^']|'')*'|\w+)"
        + @"|RESET\s+" + ScopePattern + @"(?:search_path|schema))\s*;?\s*\z",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);

    /// <summary>Handle supplying shared execution limits and diagnostics for unpooled connections.</summary>
    private SqlSession? _settings;

    /// <summary>Ordered schemas for unqualified lookup. The first entry receives unqualified creations.</summary>
    private string[] _path = DefaultPath;

    /// <summary>Gets the ordered search path.</summary>
    internal string[] Path => Volatile.Read(ref Settings._path);

    /// <summary>Gets this handle's diagnostic store.</summary>
    internal SqlDiagnosticLog Log { get; private set; } = new();

    /// <summary>Gets the owner of handle-wide settings.</summary>
    private SqlSession Settings => _settings ?? this;

    /// <summary>Gets the search path of settings that may not exist yet.</summary>
    /// <param name="session">Settings, or null when none were created.</param>
    /// <returns>The ordered search path.</returns>
    internal static string[] PathOf(SqlSession? session) => session?.Path ?? DefaultPath;

    /// <summary>Creates a case-insensitive registry for a session namespace.</summary>
    /// <typeparam name="T">Stored entry.</typeparam>
    /// <returns>Empty session registry.</returns>
    internal static Dictionary<string, T> CreateRegistry<T>()
    {
#if NET11_0_OR_GREATER
        return [with(StringComparer.OrdinalIgnoreCase)];
#else
        return new(StringComparer.OrdinalIgnoreCase);
#endif
    }

    /// <summary>Applies a USE, SET or RESET statement.</summary>
    /// <param name="sql">Statement text.</param>
    /// <param name="definitions">Visible schemas.</param>
    /// <returns>Whether the statement was a session setting.</returns>
    /// <exception cref="KeyNotFoundException">An unknown catalog or schema.</exception>
    /// <exception cref="FormatException">An empty or over-qualified path entry.</exception>
    internal bool TryApply(string sql, SqlDefinitions definitions)
    {
        var text = sql.AsSpan().TrimStart();
        if (text.StartsWith("PREPARE", StringComparison.OrdinalIgnoreCase) || text.StartsWith("DEALLOCATE", StringComparison.OrdinalIgnoreCase))
        {
            ApplyPrepared(sql);
            return true;
        }

        if (!text.StartsWith("USE", StringComparison.OrdinalIgnoreCase) && !text.StartsWith("SET", StringComparison.OrdinalIgnoreCase)
            && !text.StartsWith("RESET", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        using var budget = new SqlStatementLimits.Scope(Limits?.Begin());
        var settings = Settings;
        return settings.TryApplySetting(sql) || TryApplyVariable(sql) || TryResetRejects(sql) || settings.Apply(sql, definitions);
    }

    /// <summary>Resolves one optionally catalog-qualified schema.</summary>
    /// <param name="component">Path entry.</param>
    /// <param name="definitions">Visible schemas.</param>
    /// <returns>Schema name.</returns>
    /// <exception cref="KeyNotFoundException">An unknown catalog or schema.</exception>
    /// <exception cref="FormatException">An empty or over-qualified entry.</exception>
    private static string Component(string component, SqlDefinitions definitions)
    {
        var parts = Split(component, '.').ConvertAll(static part => SqlIdentifier.Decode(part.Trim()));
        if (parts.Count > 2 || parts.Exists(static part => part.Length == 0))
        {
            throw new FormatException($"Invalid search path entry '{component}'.");
        }

        if (parts.Count == 2 && !parts[0].Equals(SqlInformation.Catalog, StringComparison.OrdinalIgnoreCase))
        {
            throw new KeyNotFoundException($"Unknown catalog '{parts[0]}'.");
        }

        var schema = SqlQuotedNames.Encode(parts[^1]);
        if (!definitions.HasSchema(schema) && SqlQuotedNames.Respell(schema) is { } other)
        {
            schema = other;
        }

        return definitions.HasSchema(schema) ? schema : throw new KeyNotFoundException($"Unknown schema '{parts[^1]}'.");
    }

    /// <summary>Splits text at delimiters outside double-quoted identifiers.</summary>
    /// <param name="text">Text to split.</param>
    /// <param name="delimiter">Separator.</param>
    /// <returns>Parts in order.</returns>
    private static List<string> Split(string text, char delimiter)
    {
        var parts = new List<string>();
        var start = 0;
        var quoted = false;
        for (var index = 0; index < text.Length; index++)
        {
            if (text[index] == '"')
            {
                quoted = !quoted;
            }
            else if (!quoted && text[index] == delimiter)
            {
                parts.Add(text[start..index]);
                start = index + 1;
            }
        }

        parts.Add(text[start..]);
        return parts;
    }

    /// <summary>Applies a statement that starts like a session setting.</summary>
    /// <param name="sql">Statement text.</param>
    /// <param name="definitions">Visible schemas.</param>
    /// <returns>Whether the statement was a session setting.</returns>
    /// <exception cref="KeyNotFoundException">An unknown catalog or schema.</exception>
    /// <exception cref="FormatException">An empty or over-qualified path entry.</exception>
    private bool Apply(string sql, SqlDefinitions definitions)
    {
        var match = Statement.Match(sql.TrimEnd());
        if (!match.Success)
        {
            return false;
        }

        RequireSession(match);
        var use = match.Groups["use"];
        var value = match.Groups["value"];
        string[] path;
        if (use.Success)
        {
            var name = use.Value;
            path = [name.Equals(SqlInformation.Catalog, StringComparison.OrdinalIgnoreCase) ? SqlInformation.Schema : Component(name, definitions)];
        }
        else if (value.Success)
        {
            var setting = value.Value is ['\'', .., '\''] ? value.Value[1..^1].Replace("''", "'", StringComparison.Ordinal) : value.Value;
            var components = match.Groups["option"].Value.Equals("schema", StringComparison.OrdinalIgnoreCase) ? [setting] : Split(setting, ',');
            path = components.ConvertAll(component => Component(component, definitions)).ToArray();
        }
        else
        {
            path = DefaultPath;
        }

        Volatile.Write(ref _path, path);
        return true;
    }
}
