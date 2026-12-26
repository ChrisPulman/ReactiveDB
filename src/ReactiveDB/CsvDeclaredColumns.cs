// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.RegularExpressions;

namespace ReactiveDB;

/// <summary>Binds named CSV converters through the ordinary SQL column type system.</summary>
internal static class CsvDeclaredColumns
{
    /// <summary>One SQL string key and SQL string type declaration.</summary>
    private static readonly Regex Entry = new(
        @"\A\s*'(?<name>(?:[^']|'')*)'\s*:\s*'(?<type>(?:[^']|'')*)'\s*\z",
        RegexOptions.CultureInvariant | RegexOptions.NonBacktracking,
        TimeSpan.FromSeconds(1));

    /// <summary>Parses a nonempty SQL map of output names to declared SQL types.</summary>
    /// <param name="text">Map text including enclosing braces.</param>
    /// <returns>Case-insensitive converters in declaration order.</returns>
    /// <exception cref="ArgumentNullException">Map text is null.</exception>
    /// <exception cref="FormatException">A name, entry or SQL type is invalid.</exception>
    internal static Dictionary<string, Func<string, object?>> Parse(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var trimmed = text.Trim();
        if (trimmed.Length < 2 || trimmed[0] != '{' || trimmed[^1] != '}' || string.IsNullOrWhiteSpace(trimmed[1..^1]))
        {
            throw new FormatException("Declared columns require a nonempty map of quoted names to quoted SQL types.");
        }

        var result = new Dictionary<string, Func<string, object?>>(StringComparer.OrdinalIgnoreCase);
        foreach (var item in SqlGrammar.Split(trimmed[1..^1]))
        {
            var match = Entry.Match(item);
            if (!match.Success)
            {
                throw new FormatException("Each declared column requires a quoted name and quoted SQL type separated by a colon.");
            }

            var name = match.Groups["name"].Value.Replace("''", "'", StringComparison.Ordinal);
            var type = match.Groups["type"].Value.Replace("''", "'", StringComparison.Ordinal).Trim();
            ValidateName(name, result);

            var column = new SqlColumn($"value {type}", [], []);
            if (!column.TypeName.Trim().Equals(type, StringComparison.OrdinalIgnoreCase))
            {
                throw new FormatException("Column declarations must contain only a SQL type.");
            }

            result.Add(name, column.ConvertValue);
        }

        return result;
    }

    /// <summary>Validates a unique, nonempty output name.</summary>
    /// <param name="name">Decoded output name.</param>
    /// <param name="columns">Previously declared columns.</param>
    /// <exception cref="FormatException">The name is invalid or repeated.</exception>
    private static void ValidateName(string name, Dictionary<string, Func<string, object?>> columns)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Contains('\0') || columns.ContainsKey(name))
        {
            throw new FormatException($"Invalid or duplicate column name '{name}'.");
        }
    }
}
