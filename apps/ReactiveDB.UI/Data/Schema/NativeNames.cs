// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Frozen;
using System.Globalization;

namespace ReactiveDB.UI.Data.Schema;

/// <summary>Writes names for the ReactiveDB engine, which accepts quotes only where a name is read.</summary>
internal static class NativeNames
{
    /// <summary>Schema of tables without one.</summary>
    internal const string DefaultSchema = "main";

    /// <summary>Character that the engine stores between a schema and a name. It must never appear in SQL.</summary>
    internal const char StoredSeparator = '⁀';

    /// <summary>Characters of a name that every source accepts.</summary>
    private const int LongestName = 63;

    /// <summary>Words with a meaning in expressions.</summary>
    private static readonly FrozenSet<string> Keywords = FrozenSet.Create(
        StringComparer.OrdinalIgnoreCase,
        ("ALL ALTER ANALYZE AND ANTI AS ASC BEGIN BETWEEN BIGINT BOOLEAN BY CASE CAST CHECK COMMIT CONSTRAINT CREATE CROSS CURRENT DATABASE DATE DECIMAL DEFAULT DELETE DESC "
        + "DESCRIBE DISTINCT DOUBLE DROP ELSE END EXCEPT EXISTS EXPLAIN FALSE FETCH FILTER FIRST FOLLOWING FROM FULL GROUP HAVING IF ILIKE IN INDEX INNER INSERT INTEGER "
        + "INTERSECT INTERVAL INTO IS JOIN KEY LAST LATERAL LEFT LIKE LIMIT NATURAL NEXT NOT NULL NULLS OFFSET ON ONLY OR ORDER OUTER OVER PARTITION PIVOT PRECEDING PRIMARY "
        + "QUALIFY RANGE RECURSIVE REFERENCES REPLACE RETURNING RIGHT ROLLBACK ROW ROWS SCHEMA SELECT SEMI SET SHOW TABLE THEN TIMESTAMP TRANSACTION TRUE TRY_CAST UNBOUNDED "
        + "UNION UNIQUE UNPIVOT UPDATE USING VALUES VARCHAR VIEW WHEN WHERE WINDOW WITH").Split(' '));

    /// <summary>Words that break statements when they name a column or table.</summary>
    private static readonly FrozenSet<string> Unusable = FrozenSet.Create(StringComparer.OrdinalIgnoreCase, ["FROM", "JOIN", "RETURNING", "WHERE"]);

    /// <summary>Writes a name where it is declared. The engine accepts no quotes there.</summary>
    /// <param name="name">Exact name.</param>
    /// <returns>The name itself.</returns>
    /// <exception cref="ArgumentException">The engine cannot store the name.</exception>
    internal static string Declared(string name)
    {
        _ = Require.Text(name, "Enter a name.");
        Require.That(IsWord(name), $"{name} can contain only letters, digits and underscores.");
        Require.That(!Unusable.Contains(name), $"{name} is a reserved word. Choose another name.");
        return name;
    }

    /// <summary>Reports whether a table or column of another source can keep its name.</summary>
    /// <param name="name">Name.</param>
    /// <returns>Whether the engine can declare the name.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static bool CanDeclare(string name) => IsWord(name) && !char.IsDigit(name[0]) && !Unusable.Contains(name);

    /// <summary>Changes the characters of a name that the engine does not accept. Letters of every language stay.</summary>
    /// <param name="text">Name in another source or in a file.</param>
    /// <param name="fallback">Name used when nothing remains.</param>
    /// <returns>A name that can be declared.</returns>
    internal static string Nearest(string text, string fallback)
    {
        var name = string.Concat(Array.ConvertAll(text.Trim().Normalize().ToCharArray(), static character => char.IsLetterOrDigit(character) ? character : '_'));
        if (name.AsSpan().Trim('_').IsEmpty)
        {
            return fallback;
        }

        // Only names in ASCII can be reserved words.
        return System.Text.Ascii.IsValid(name) ? SqlName.Simple(name, fallback) : $"{(char.IsDigit(name[0]) ? "_" : string.Empty)}{name[..Math.Min(name.Length, LongestName)]}";
    }

    /// <summary>Writes a column where it is read.</summary>
    /// <param name="name">Exact name.</param>
    /// <returns>The SQL name.</returns>
    internal static string Column(string name) => IsWord(name) && !char.IsDigit(name[0]) && !Keywords.Contains(name) ? name : SqlName.Quote(name, '"', '"');

    /// <summary>Writes a table or view with its schema, so that the search path does not matter.</summary>
    /// <param name="relation">Table or view.</param>
    /// <returns>The SQL name.</returns>
    internal static string Relation(CatalogItem relation)
    {
        var separator = relation.Name.IndexOf(StoredSeparator, StringComparison.Ordinal);
        var name = separator < 0 ? $"{Part(relation.Schema ?? DefaultSchema)}.{Part(relation.Name)}" : $"{Part(relation.Name[..separator])}.{Part(relation.Name[(separator + 1)..])}";
        return relation.Database is { } database ? $"{Part(database)}.{name}" : name;
    }

    /// <summary>Creates a constraint name that is free in a table.</summary>
    /// <param name="key">Unnamed key.</param>
    /// <param name="table">Table name.</param>
    /// <param name="used">Names in use. The new name is added.</param>
    /// <returns>The name.</returns>
    internal static string Key(KeyModel key, string table, HashSet<string> used)
    {
        var name = key.IsPrimary ? $"pk_{table}" : $"uq_{table}_{string.Join('_', key.Columns)}";
        var candidate = name;
        for (var suffix = 2; !used.Add(candidate); suffix++)
        {
            candidate = $"{name}_{suffix.ToString(CultureInfo.InvariantCulture)}";
        }

        return candidate;
    }

    /// <summary>Recognizes a constraint name that the engine generated, which no statement accepts.</summary>
    /// <param name="name">Constraint name.</param>
    /// <param name="table">Table name.</param>
    /// <returns>Whether the constraint has no real name.</returns>
    internal static bool IsGenerated(string name, string table) =>
        name.Contains(StoredSeparator, StringComparison.Ordinal)
        || (name.StartsWith($"{table}_", StringComparison.OrdinalIgnoreCase)
            && (name.EndsWith("_pkey", StringComparison.Ordinal) || name.EndsWith("_key", StringComparison.Ordinal) || name.EndsWith("_fkey", StringComparison.Ordinal)));

    /// <summary>Writes one part of a qualified name, where keywords need no quotes.</summary>
    /// <param name="name">Exact name.</param>
    /// <returns>The SQL name.</returns>
    private static string Part(string name) => IsWord(name) ? name : SqlName.Quote(name, '"', '"');

    /// <summary>Reports whether a name can be written without quotes.</summary>
    /// <param name="name">Exact name.</param>
    /// <returns>Whether it contains only letters, digits and connecting characters.</returns>
    private static bool IsWord(string name)
    {
        foreach (var character in name)
        {
            var isWord = character is not StoredSeparator
                && (char.IsLetterOrDigit(character) || char.GetUnicodeCategory(character) is UnicodeCategory.ConnectorPunctuation or UnicodeCategory.NonSpacingMark);
            if (!isWord)
            {
                return false;
            }
        }

        return name.Length != 0;
    }
}
