// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Builds destination declarations from validated SQLite metadata and storage profiles.</summary>
internal static class SqliteImportSchema
{
    /// <summary>Builds ordinary destination columns and an ordered primary key.</summary>
    /// <param name="columns">Source table metadata.</param>
    /// <param name="profiles">Observed storage profiles in declaration order.</param>
    /// <returns>Column and constraint text accepted by a SQL table.</returns>
    /// <exception cref="InvalidDataException">A column name or profile layout is invalid.</exception>
    internal static string Declaration(IReadOnlyList<SqliteColumnInfo> columns, SqliteStorageProfile[] profiles)
    {
        ArgumentNullException.ThrowIfNull(columns);
        ArgumentNullException.ThrowIfNull(profiles);
        if (profiles.Length != columns.Count)
        {
            throw new InvalidDataException("SQLite import profiles do not match the source columns.");
        }

        var declarations = new List<string>(columns.Count + 1);
        var keys = new SortedDictionary<int, string>();
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var column in columns)
        {
            ValidateName(column.Name);
            if (!names.Add(column.Name) || (uint)column.Ordinal >= (uint)profiles.Length)
            {
                throw new InvalidDataException("Invalid SQLite import column layout.");
            }

            var type = profiles[column.Ordinal].Declaration(column.Affinity);
            var required = column.IsNotNull || column.IsRowIdAlias ? " NOT NULL" : string.Empty;
            declarations.Add($"{column.Name} {type}{required}{SqliteImportDefault.Clause(column, type)}");
            if (column.PrimaryKeyOrdinal > 0 && !keys.TryAdd(column.PrimaryKeyOrdinal, column.Name))
            {
                throw new InvalidDataException("Duplicate SQLite primary key position.");
            }
        }

        if (keys.Count != 0)
        {
            declarations.Add($"PRIMARY KEY ({string.Join(", ", keys.Values)})");
        }

        return string.Join(", ", declarations);
    }

    /// <summary>Requires a plain ASCII identifier safe for destination declarations.</summary>
    /// <param name="name">Destination table or column name.</param>
    /// <exception cref="InvalidDataException">The name is not a plain ASCII identifier.</exception>
    internal static void ValidateName(string name)
    {
        if (string.IsNullOrEmpty(name) || !IsStart(name[0]))
        {
            throw new InvalidDataException("SQLite import requires plain ASCII identifiers.");
        }

        foreach (var character in name)
        {
            if (!IsStart(character) && !char.IsAsciiDigit(character))
            {
                throw new InvalidDataException("SQLite import requires plain ASCII identifiers.");
            }
        }
    }

    /// <summary>Recognizes the leading character of a destination identifier.</summary>
    /// <param name="character">Candidate character.</param>
    /// <returns>Whether the character is an ASCII letter or underscore.</returns>
    private static bool IsStart(char character) => char.IsAsciiLetter(character) || character == '_';
}
