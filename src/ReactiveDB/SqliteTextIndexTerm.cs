// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Translates the narrow SQLite ASCII text expression index family.</summary>
internal static class SqliteTextIndexTerm
{
    /// <summary>Validates a declared text argument and emits a native SQL term.</summary>
    /// <param name="function">Canonical native text function.</param>
    /// <param name="name">Decoded source column.</param>
    /// <param name="info">Required source declarations.</param>
    /// <returns>Canonical expression key.</returns>
    /// <exception cref="InvalidDataException">The expression cannot be represented.</exception>
    internal static string Translate(string function, string name, SqliteTableInfo? info)
    {
        SqliteImportSchema.ValidateName(name);
        if (info is not null)
        {
            foreach (var column in info.Columns)
            {
                if (SqliteNameComparer.Instance.Equals(column.Name, name) && column.Affinity == SqliteAffinity.Text)
                {
                    return $"{function}({column.Name})";
                }
            }
        }

        throw new InvalidDataException("SQLite text expression index expressions require a declared TEXT affinity column with a representable name.");
    }

    /// <summary>Checks profiled destination storage before publishing an expression index.</summary>
    /// <param name="columns">Translated index terms.</param>
    /// <param name="table">Loaded destination table.</param>
    /// <returns>Whether every case argument remains VARCHAR.</returns>
    internal static bool Supports(string[] columns, SqlTable table)
    {
        foreach (var term in columns)
        {
            var start = term.IndexOf('(');
            if (start < 0)
            {
                continue;
            }

            var offset = table.Layout.Selectors.IndexOf(term[(start + 1)..^1]);
            if (offset < 0 || !table.Layout.Columns[offset].Stores("VARCHAR"))
            {
                return false;
            }
        }

        return true;
    }
}
