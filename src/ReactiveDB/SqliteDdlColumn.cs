// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace ReactiveDB;

/// <summary>A column definition from SQLite schema SQL.</summary>
/// <param name="Name">The decoded column name.</param>
/// <param name="DeclaredType">The declared type.</param>
/// <param name="NotNull">Whether NOT NULL is declared.</param>
/// <param name="PrimaryKey">Whether an inline primary key is declared.</param>
/// <param name="Descending">Whether the inline primary key is descending.</param>
/// <param name="DefaultSql">The raw default expression.</param>
internal sealed record SqliteDdlColumn(string Name, string DeclaredType, bool NotNull, bool PrimaryKey, bool Descending, string? DefaultSql)
{
    /// <summary>Inline uniqueness constraint.</summary>
    private const string UniqueKeyword = "UNIQUE";

    /// <summary>Constraint keywords.</summary>
    private static readonly string[] ConstraintKeywords =
        ["CONSTRAINT", "PRIMARY", "NOT", "NULL", UniqueKeyword, "CHECK", "DEFAULT", "COLLATE", "REFERENCES", "GENERATED", "AS"];

    /// <summary>Gets the normalized inner generated expression, or null for ordinary columns.</summary>
    internal string? GeneratedSql { get; init; }

    /// <summary>Gets a value indicating whether the generated column uses stored persistence.</summary>
    internal bool IsStored { get; init; }

    /// <summary>Gets the effective declared column collation.</summary>
    internal string Collation { get; init; } = "BINARY";

    /// <summary>Parses one tokenized column definition.</summary>
    /// <param name="keywords">The column keywords.</param>
    /// <param name="keys">Optional collector for supported import constraints.</param>
    /// <param name="automatic">Optional collector for automatic index constraints.</param>
    /// <returns>The parsed column.</returns>
    /// <exception cref="ArgumentNullException">The lexical items are null.</exception>
    /// <exception cref="InvalidDataException">The column definition is malformed.</exception>
    internal static SqliteDdlColumn Parse(string[] keywords, SqliteImportKeys? keys = null, SqliteAutoIndex? automatic = null)
    {
        ArgumentNullException.ThrowIfNull(keywords);
        if (keywords.Length == 0)
        {
            throw new InvalidDataException("Missing column definition.");
        }

        var name = SqliteDdlTokens.Identifier(keywords[0]);
        var index = 1;
        var type = ReadType(keywords, ref index);
        var column = new SqliteDdlColumn(name, type, false, false, false, null);
        while (index < keywords.Length)
        {
            var keyword = keywords[index];
            if (keys is not null && ReadImportConstraint(column.Name, keywords, ref index, keys))
            {
                CollectAutomatic(automatic, column, keyword);
                continue;
            }

            column = ReadConstraint(column, keywords, ref index);
            CollectAutomatic(automatic, column, keyword);
        }

        if (column.GeneratedSql is not null && (column.DefaultSql is not null || column.PrimaryKey))
        {
            throw new InvalidDataException("Generated columns cannot declare DEFAULT or PRIMARY KEY.");
        }

        return column;
    }

    /// <summary>Records an inline index after its constraint is consumed.</summary>
    /// <param name="automatic">Optional automatic index collector.</param>
    /// <param name="column">Column metadata, including primary-key direction.</param>
    /// <param name="keyword">Parsed constraint introducer.</param>
    private static void CollectAutomatic(SqliteAutoIndex? automatic, SqliteDdlColumn column, string keyword)
    {
        if (Is(keyword, UniqueKeyword))
        {
            automatic?.Inline(column.Name, false, false);
        }
        else if (Is(keyword, "PRIMARY"))
        {
            automatic?.Inline(column.Name, true, column.Descending);
        }
    }

    /// <summary>Collects supported inline keys only at a parsed column constraint boundary.</summary>
    /// <param name="name">Decoded owning column name.</param>
    /// <param name="keywords">Column declaration tokens.</param>
    /// <param name="index">Constraint introducer, advanced when handled.</param>
    /// <param name="keys">Import constraint collector.</param>
    /// <returns>Whether an import key constraint was consumed.</returns>
    private static bool ReadImportConstraint(string name, string[] keywords, ref int index, SqliteImportKeys keys)
    {
        if (Is(keywords[index], "CHECK"))
        {
            index++;
            keys.InlineCheck(keywords, ref index);
            return true;
        }

        if (Is(keywords[index], "REFERENCES"))
        {
            keys.Reference([name], keywords, ref index);
            return true;
        }

        if (!Is(keywords[index], UniqueKeyword))
        {
            return false;
        }

        index++;
        keys.InlineUnique(name, keywords, ref index);
        return true;
    }

    /// <summary>Consumes one column constraint.</summary>
    /// <param name="column">The current column metadata.</param>
    /// <param name="keywords">The schema lexical items.</param>
    /// <param name="index">The current position, advanced on success.</param>
    /// <returns>The parsed result.</returns>
    /// <exception cref="InvalidDataException">The schema syntax is malformed.</exception>
    private static SqliteDdlColumn ReadConstraint(SqliteDdlColumn column, string[] keywords, ref int index)
    {
        var keyword = keywords[index];
        index++;
        if (Is(keyword, "GENERATED") || Is(keyword, "AS"))
        {
            return ReadGenerated(column, keyword, keywords, ref index);
        }

        if (Is(keyword, "PRIMARY"))
        {
            return column with { PrimaryKey = true, Descending = ReadPrimaryKey(keywords, ref index) };
        }

        if (Is(keyword, "NOT"))
        {
            Require(keywords, ref index, "NULL");
            return column with { NotNull = true };
        }

        if (Is(keyword, "DEFAULT"))
        {
            return column with { DefaultSql = ReadDefault(keywords, ref index) };
        }

        if (Is(keyword, "COLLATE"))
        {
            Take(keywords, ref index);
            var collation = SqliteDdlTokens.Identifier(keywords[index - 1]);
            return column with { Collation = collation };
        }

        SkipConstraint(keyword, keywords, ref index);
        return column;
    }

    /// <summary>Consumes a generated expression and its optional persistence keyword.</summary>
    /// <param name="column">Current column metadata.</param>
    /// <param name="keyword">Generated constraint introducer.</param>
    /// <param name="keywords">Declaration tokens.</param>
    /// <param name="index">Current position, advanced on success.</param>
    /// <returns>Column with its generated expression.</returns>
    /// <exception cref="InvalidDataException">The declaration is malformed or repeated.</exception>
    private static SqliteDdlColumn ReadGenerated(SqliteDdlColumn column, string keyword, string[] keywords, ref int index)
    {
        if (column.GeneratedSql is not null)
        {
            throw new InvalidDataException("Duplicate generated column expression.");
        }

        if (Is(keyword, "GENERATED"))
        {
            Require(keywords, ref index, "ALWAYS");
            Require(keywords, ref index, "AS");
        }

        var start = index + 1;
        SkipGroup(keywords, ref index);
        if (index - 1 == start)
        {
            throw new InvalidDataException("Empty generated column expression.");
        }

        var expression = string.Join(" ", keywords, start, index - start - 1);
        var stored = false;
        if (index < keywords.Length && (Is(keywords[index], "VIRTUAL") || Is(keywords[index], "STORED")))
        {
            stored = Is(keywords[index], "STORED");
            index++;
        }

        return column with { GeneratedSql = expression, IsStored = stored };
    }

    /// <summary>Consumes constraints that do not affect stored values.</summary>
    /// <param name="keyword">Constraint introducer.</param>
    /// <param name="keywords">Column declaration tokens.</param>
    /// <param name="index">Current position.</param>
    private static void SkipConstraint(string keyword, string[] keywords, ref int index)
    {
        if (Is(keyword, "CONSTRAINT"))
        {
            Take(keywords, ref index);
        }
        else if (Is(keyword, "CHECK"))
        {
            SkipGroup(keywords, ref index);
        }
        else if (Is(keyword, "REFERENCES"))
        {
            ReadReferences(keywords, ref index);
        }
        else if (!Is(keyword, UniqueKeyword) && !Is(keyword, "NULL") && !Is(keyword, "AUTOINCREMENT"))
        {
            ReadConflict(keyword, keywords, ref index);
        }
    }

    /// <summary>Consumes a conflict resolution clause.</summary>
    /// <param name="keyword">The SQL keyword.</param>
    /// <param name="keywords">The schema lexical items.</param>
    /// <param name="index">The current position, advanced on success.</param>
    /// <exception cref="InvalidDataException">The schema syntax is malformed.</exception>
    private static void ReadConflict(string keyword, string[] keywords, ref int index)
    {
        if (!Is(keyword, "ON"))
        {
            throw new InvalidDataException("Invalid column constraint.");
        }

        Require(keywords, ref index, "CONFLICT");
        Take(keywords, ref index);
    }

    /// <summary>Consumes declared type syntax.</summary>
    /// <param name="keywords">The schema lexical items.</param>
    /// <param name="index">The current position, advanced on success.</param>
    /// <returns>The parsed result.</returns>
    /// <exception cref="InvalidDataException">The schema syntax is malformed.</exception>
    private static string ReadType(string[] keywords, ref int index)
    {
        var typeStart = index;
        while (index < keywords.Length && !IsConstraint(keywords[index]))
        {
            if (keywords[index] == "(")
            {
                SkipGroup(keywords, ref index);
            }
            else if (keywords[index] is ")" or ",")
            {
                throw new InvalidDataException("Invalid declared type.");
            }
            else
            {
                index++;
            }
        }

        return string.Join(" ", keywords[typeStart..index]);
    }

    /// <summary>Consumes default syntax.</summary>
    /// <param name="keywords">The schema lexical items.</param>
    /// <param name="index">The current position, advanced on success.</param>
    /// <returns>The parsed result.</returns>
    /// <exception cref="InvalidDataException">The schema syntax is malformed.</exception>
    private static string ReadDefault(string[] keywords, ref int index)
    {
        var start = index;
        if (index < keywords.Length && keywords[index] == "(")
        {
            SkipGroup(keywords, ref index);
        }
        else
        {
            if (index < keywords.Length && keywords[index] is "+" or "-")
            {
                index++;
            }

            Take(keywords, ref index);
        }

        return string.Join(" ", keywords[start..index]);
    }

    /// <summary>Consumes references syntax.</summary>
    /// <param name="keywords">The schema lexical items.</param>
    /// <param name="index">The current position, advanced on success.</param>
    /// <exception cref="InvalidDataException">The schema syntax is malformed.</exception>
    private static void ReadReferences(string[] keywords, ref int index)
    {
        Take(keywords, ref index);
        if (index < keywords.Length && keywords[index] == "(")
        {
            SkipGroup(keywords, ref index);
        }

        _ = SqliteImportKeys.ReferenceOptions(keywords, ref index);
    }

    /// <summary>Consumes primary key syntax.</summary>
    /// <param name="keywords">The schema lexical items.</param>
    /// <param name="index">The current position, advanced on success.</param>
    /// <returns>The parsed result.</returns>
    /// <exception cref="InvalidDataException">The schema syntax is malformed.</exception>
    private static bool ReadPrimaryKey(string[] keywords, ref int index)
    {
        Require(keywords, ref index, "KEY");
        var descending = false;
        if (index < keywords.Length && (Is(keywords[index], "ASC") || Is(keywords[index], "DESC")))
        {
            descending = Is(keywords[index], "DESC");
            index++;
        }

        return descending;
    }

    /// <summary>Validates schema syntax.</summary>
    /// <param name="keyword">The SQL keyword.</param>
    /// <param name="expected">The required SQL keyword.</param>
    /// <returns>The parsed result.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool Is(string keyword, string expected) => string.Equals(keyword, expected, StringComparison.OrdinalIgnoreCase);

    /// <summary>Recognizes the start of a column constraint.</summary>
    /// <param name="keyword">Candidate keyword.</param>
    /// <returns>Whether the type declaration ends here.</returns>
    private static bool IsConstraint(string keyword)
    {
        foreach (var candidate in ConstraintKeywords)
        {
            if (Is(keyword, candidate))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Validates schema syntax.</summary>
    /// <param name="keywords">The schema lexical items.</param>
    /// <param name="index">The current position, advanced on success.</param>
    /// <exception cref="InvalidDataException">The schema syntax is malformed.</exception>
    private static void Take(string[] keywords, ref int index)
    {
        if (index >= keywords.Length || keywords[index] is "(" or ")" or ",")
        {
            throw new InvalidDataException("Incomplete column constraint.");
        }

        index++;
    }

    /// <summary>Validates schema syntax.</summary>
    /// <param name="keywords">The schema lexical items.</param>
    /// <param name="index">The current position, advanced on success.</param>
    /// <param name="expected">The required SQL keyword.</param>
    /// <exception cref="InvalidDataException">The schema syntax is malformed.</exception>
    private static void Require(string[] keywords, ref int index, string expected)
    {
        if (index >= keywords.Length || !Is(keywords[index], expected))
        {
            throw new InvalidDataException("Incomplete column constraint.");
        }

        index++;
    }

    /// <summary>Validates schema syntax.</summary>
    /// <param name="keywords">The schema lexical items.</param>
    /// <param name="index">The current position, advanced on success.</param>
    /// <exception cref="InvalidDataException">The schema syntax is malformed.</exception>
    private static void SkipGroup(string[] keywords, ref int index)
    {
        Require(keywords, ref index, "(");
        var depth = 1;
        while (index < keywords.Length)
        {
            var keyword = keywords[index];
            index++;
            if (keyword == "(")
            {
                depth++;
            }
            else if (keyword == ")")
            {
                depth--;
                if (depth == 0)
                {
                    return;
                }
            }
        }

        throw new InvalidDataException("Unterminated column expression.");
    }
}
