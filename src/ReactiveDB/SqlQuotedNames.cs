// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Frozen;
using System.Globalization;
using System.Text;
using Row = System.Collections.Generic.IReadOnlyDictionary<string, object?>;

namespace ReactiveDB;

/// <summary>Lowers quoted SQL names to single words so that every statement form accepts them, and restores the written names.</summary>
/// <remarks>
/// A quoted name that is already an ordinary word loses its quotes. Any other name becomes a reversible word: a prefix, then
/// the letters, digits and underscores of the name, with each remaining UTF-16 unit written as a marker and four hexadecimal digits.
/// </remarks>
internal static class SqlQuotedNames
{
    /// <summary>The letter that introduces an encoded character.</summary>
    internal const char Marker = '\u02BA';

    /// <summary>The prefix of every encoded name.</summary>
    internal const string Prefix = "_\u02BA";

    /// <summary>The number of digits that follow each marker.</summary>
    private const int Digits = 4;

    /// <summary>Shared conversion for column names, path components and catalog keys.</summary>
    private static readonly Converter<string, string> DecodeWord = Decode;

    /// <summary>Words that the grammar reads as syntax where a name can stand.</summary>
    private static readonly FrozenSet<string> Reserved = FrozenSet.ToFrozenSet(
        [
            "ALL", "ALTER", "AND", "ANTI", "AS", "ASC", "ASOF", "BETWEEN", "BY", "CASE", "CAST", "CHECK", "COLLATE", "CONSTRAINT", "CREATE", "CROSS",
            "CURRENT_CATALOG", "CURRENT_DATE", "CURRENT_SCHEMA", "CURRENT_TIME", "CURRENT_TIMESTAMP", "DEFAULT", "DELETE", "DESC", "DISTINCT", "DROP",
            "ELSE", "END", "EXCEPT", "EXISTS", "FALSE", "FETCH", "FOR", "FOREIGN", "FROM", "FULL", "GROUP", "HAVING", "IN", "INNER", "INSERT",
            "INTERSECT", "INTERVAL", "INTO", "IS", "JOIN", "LATERAL", "LEFT", "LIKE", "LIMIT", "MERGE", "NATURAL", "NOT", "NULL", "OFFSET", "ON", "OR",
            "ORDER", "PIVOT", "POSITIONAL", "PRIMARY", "QUALIFY", "REFERENCES", "RETURNING", "RIGHT", "SELECT", "SEMI", "SET", "TABLE", "TABLESAMPLE",
            "THEN", "TO", "TRUE", "UNION", "UNIQUE", "UNPIVOT", "UPDATE", "USING", "VALUES", "VIEW", "WHEN", "WHERE", "WINDOW", "WITH",
        ],
        StringComparer.OrdinalIgnoreCase);

    /// <summary>First words of statements that read quoted names themselves.</summary>
    private static readonly FrozenSet<string> Opaque = FrozenSet.ToFrozenSet(["ATTACH", "DETACH", "PRAGMA", "RESET", "SET", "SHOW", "USE"], StringComparer.Ordinal);

    /// <summary>Types whose quoted field names stay part of the type text.</summary>
    private static readonly FrozenSet<string> Composites = FrozenSet.ToFrozenSet(["STRUCT", "UNION"], StringComparer.Ordinal);

    /// <summary>Marks results whose rows already carry their written names. Always empty.</summary>
    private static readonly Dictionary<string, int> Written = [];

    /// <summary>Lowers each quoted name in a comment-free statement.</summary>
    /// <param name="sql">The statement or fragment.</param>
    /// <returns>The text without quoted names.</returns>
    internal static string Lower(string sql)
    {
        if (!sql.Contains('"'))
        {
            return sql;
        }

        var tokens = SqlTokens.Tokenize(sql);
        if (IsOpaque(sql, tokens))
        {
            return sql;
        }

        var edits = new List<SqlEdit>();
        for (var index = 0; index < tokens.Count - 1; index++)
        {
            var token = tokens[index];
            if (token.Kind == SqlTokenKind.Quoted)
            {
                if (IsName(sql, tokens, index))
                {
                    edits.Add(Edit(sql, token));
                }
            }
            else if (token.Kind == SqlTokenKind.Open && index > 0 && IsComposite(sql, tokens, index))
            {
                index = Math.Max(index, SqlTokens.Matching(tokens, index));
            }
        }

        return SqlTokens.Apply(sql, edits);
    }

    /// <summary>Encodes one decoded name as a word.</summary>
    /// <param name="name">The name as written between its quotes.</param>
    /// <returns>The name itself when it is an ordinary word, otherwise its encoded form.</returns>
    internal static string Encode(string name)
    {
        if (IsPlain(name) && !Reserved.Contains(name))
        {
            return name;
        }

        var result = new StringBuilder(Prefix, Prefix.Length + (name.Length * (Digits + 1)));
        foreach (var value in name)
        {
            _ = IsKept(value) ? result.Append(value) : result.Append(Marker).Append(((int)value).ToString("X4", CultureInfo.InvariantCulture));
        }

        return result.ToString();
    }

    /// <summary>Gets the other stored form of a reserved word, which is a plain word when it was written without quotes or by an earlier release.</summary>
    /// <param name="name">The word, encoded or not.</param>
    /// <returns>The other form, or null when the name has only one form.</returns>
    internal static string? Respell(string name)
    {
        var plain = Decode(name);
        if (!Reserved.Contains(plain))
        {
            return null;
        }

        return IsEncoded(name) ? plain : Encode(name);
    }

    /// <summary>Reads the written name from a word or from the label of an expression.</summary>
    /// <param name="word">A word, encoded or not, or an expression.</param>
    /// <returns>The written name, or the expression with its names quoted.</returns>
    internal static string Decode(string word)
    {
        if (!HasEncoded(word))
        {
            return word;
        }

        if (!IsEncoded(word) || !IsSingle(word))
        {
            return Restore(word);
        }

        var result = new StringBuilder(word.Length);
        for (var index = Prefix.Length; index < word.Length; index++)
        {
            if (word[index] != Marker)
            {
                _ = result.Append(word[index]);
                continue;
            }

            if (index + Digits >= word.Length
                || !ushort.TryParse(word.AsSpan(index + 1, Digits), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var code))
            {
                return word;
            }

            _ = result.Append((char)code);
            index += Digits;
        }

        return result.ToString();
    }

    /// <summary>Reads each written name.</summary>
    /// <param name="words">The words.</param>
    /// <returns>The same array when no word is encoded, otherwise the written names.</returns>
    internal static string[] Decode(string[] words) => Array.Exists(words, HasEncoded) ? Array.ConvertAll(words, DecodeWord) : words;

    /// <summary>Reads the written names from a dotted path of words.</summary>
    /// <param name="path">The words, separated by dots.</param>
    /// <returns>The written names, separated by dots.</returns>
    internal static string DecodePath(string path) =>
        path.Contains(Prefix, StringComparison.Ordinal) ? string.Join('.', Decode(path.Split('.'))) : path;

    /// <summary>Reads the written names from a catalog key and keeps its schema separator.</summary>
    /// <param name="key">The catalog key.</param>
    /// <returns>The key with written names.</returns>
    internal static string DecodeKey(string key) =>
        key.Contains(Prefix, StringComparison.Ordinal) ? string.Join(SqlSchemaNames.Separator, Decode(key.Split(SqlSchemaNames.Separator))) : key;

    /// <summary>Gets the stored form of each written name in a catalog key.</summary>
    /// <param name="key">The key with written names.</param>
    /// <returns>The stored key.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static string EncodeKey(string key) => string.Join(SqlSchemaNames.Separator, Array.ConvertAll(key.Split(SqlSchemaNames.Separator), Encode));

    /// <summary>Determines whether a word is an encoded name.</summary>
    /// <param name="word">The word.</param>
    /// <returns>Whether decoding changes the word.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static bool IsEncoded(string word) => word.StartsWith(Prefix, StringComparison.Ordinal);

    /// <summary>Determines whether a word or an expression has an encoded name.</summary>
    /// <param name="text">The word or expression.</param>
    /// <returns>Whether decoding changes the text.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static bool HasEncoded(string text) => text.Contains(Prefix, StringComparison.Ordinal);

    /// <summary>Writes the encoded names of a statement as quoted names.</summary>
    /// <param name="sql">The lowered statement.</param>
    /// <param name="schemas">Whether to also write schema keys as qualified names.</param>
    /// <returns>Text that lowers to the same statement.</returns>
    internal static string Restore(string sql, bool schemas = false)
    {
        if (!sql.Contains(Prefix, StringComparison.Ordinal) && !(schemas && sql.Contains(SqlSchemaNames.Separator)))
        {
            return sql;
        }

        var edits = new List<SqlEdit>();
        foreach (var token in SqlTokens.Tokenize(sql))
        {
            if (token.Kind != SqlTokenKind.Word)
            {
                continue;
            }

            var word = SqlTokens.Text(sql, token);
            if (schemas || !word.Contains(SqlSchemaNames.Separator))
            {
                edits.Add(new(token.Start, token.Length, string.Join('.', Array.ConvertAll(word.Split(SqlSchemaNames.Separator), Write))));
            }
        }

        return SqlTokens.Apply(sql, edits);
    }

    /// <summary>Writes one word as SQL.</summary>
    /// <param name="word">The word, encoded or not.</param>
    /// <returns>The word, or the quoted name that it encodes.</returns>
    internal static string Write(string word) => IsEncoded(word) ? SqlIdentifier.Quote(Decode(word)) : word;

    /// <summary>Finds a named value, also accepting a value registered under the written name.</summary>
    /// <typeparam name="T">The value type.</typeparam>
    /// <param name="values">The named values.</param>
    /// <param name="name">The word or dotted path to find.</param>
    /// <param name="value">The value.</param>
    /// <returns>Whether the value exists.</returns>
    internal static bool TryFind<T>(IReadOnlyDictionary<string, T> values, string name, [System.Diagnostics.CodeAnalysis.MaybeNullWhen(false)] out T value) =>
        values.TryGetValue(name, out value)
        || (name.Contains(Prefix, StringComparison.Ordinal) && values.TryGetValue(DecodePath(name), out value))
        || (Reserved.Contains(name) && values.TryGetValue(Encode(name), out value));

    /// <summary>Names input columns by the words that a statement uses for them.</summary>
    /// <typeparam name="TRow">The row type. Only a row of labeled values can have a label with a dot that is not a path.</typeparam>
    /// <typeparam name="T">The value type.</typeparam>
    /// <param name="columns">The columns, named as their source labels them.</param>
    /// <param name="sql">The lowered statement.</param>
    /// <param name="joined">Whether the columns come from join inputs, which are named before the join.</param>
    /// <returns>The same columns when the statement has no encoded name or each label is an ordinary word.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="columns"/> is null.</exception>
    internal static IReadOnlyDictionary<string, T> Name<TRow, T>(IReadOnlyDictionary<string, T> columns, string sql, bool joined)
    {
        ArgumentNullException.ThrowIfNull(columns);
        if (joined || !sql.Contains(Prefix, StringComparison.Ordinal) || !Array.Exists([.. columns.Keys], static name => !IsNamed(name)))
        {
            return columns;
        }

        var result = new Dictionary<string, T>(columns.Count, StringComparer.OrdinalIgnoreCase);
        foreach (var column in columns)
        {
            result.Add(IsNamed(column.Key) ? column.Key : Encode(Decode(column.Key)), column.Value);
        }

        return result;

        static bool IsNamed(string name) => IsLabel(name) || (typeof(TRow) != typeof(Row) && name.Contains('.'));
    }

    /// <summary>Names the columns of a join input by the words that a statement uses for them.</summary>
    /// <param name="input">The input.</param>
    /// <param name="sql">The lowered statement.</param>
    /// <param name="token">Cancels the scan.</param>
    /// <returns>The same input when the statement has no encoded name or each label is an ordinary word.</returns>
    internal static SqlResult Name(SqlResult input, string sql, CancellationToken token)
    {
        if (!sql.Contains(Prefix, StringComparison.Ordinal) || Array.TrueForAll(input.Names, IsLabel))
        {
            return input;
        }

        var names = Array.ConvertAll(input.Names, static name => IsLabel(name) ? name : Encode(Decode(name)));
        return input with { Names = names, Rows = SqlSet.Remap(input.Rows, names, input.Names, token) };
    }

    /// <summary>Labels a result row with its written names.</summary>
    /// <param name="row">The row.</param>
    /// <param name="ordinals">The written names of earlier rows with the same columns, when already known.</param>
    /// <returns>The same row when no name is encoded.</returns>
    /// <exception cref="FormatException">Two columns have the same written name.</exception>
    internal static Row Present(Row row, ref Dictionary<string, int>? ordinals)
    {
        if (ordinals is null && IsWritten(row))
        {
            ordinals = Written;
        }

        if (ordinals is null)
        {
            var encoded = false;
#if NET11_0_OR_GREATER
            ordinals = [with(row.Count, StringComparer.OrdinalIgnoreCase)];
#else
            ordinals = new(row.Count, StringComparer.OrdinalIgnoreCase);
#endif
            foreach (var name in row.Keys)
            {
                encoded |= HasEncoded(name);
                if (!ordinals.TryAdd(Decode(name), ordinals.Count))
                {
                    throw new FormatException("Duplicate projection column.");
                }
            }

            if (!encoded)
            {
                ordinals.Clear();
            }
        }

        return ordinals.Count == 0 ? row : new SqlOutputRow(ordinals, [.. row.Values]);
    }

    /// <summary>Determines whether a persisted query uses a quoted name as a relation or as a qualifier.</summary>
    /// <param name="sql">The lowered query.</param>
    /// <returns>Whether readers without quoted relation names would reject the query.</returns>
    internal static bool QualifiesEncoded(string sql)
    {
        if (!sql.Contains(Prefix, StringComparison.Ordinal))
        {
            return false;
        }

        var tokens = SqlTokens.Tokenize(sql);
        for (var index = 1; index < tokens.Count - 1; index++)
        {
            if (tokens[index].Kind == SqlTokenKind.Word
                && SqlTokens.Text(sql, tokens[index]).Contains(Prefix, StringComparison.Ordinal)
                && (tokens[index - 1].Kind == SqlTokenKind.Dot || tokens[index + 1].Kind == SqlTokenKind.Dot
                    || SqlTokens.Upper(sql, tokens[index - 1]) is "FROM" or "JOIN" or "WITH"))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Checks a projected row for encoded labels. Its shared positions already prove that the labels are distinct.</summary>
    /// <param name="row">The row.</param>
    /// <returns>Whether the row can be returned unchanged, or false when its labels need a complete check.</returns>
    private static bool IsWritten(Row row)
    {
        var labels = row switch
        {
            SqlNarrowRow narrow => narrow.Ordinals,
            SqlOutputRow output => output.Ordinals,
            _ => null,
        };
        if (labels is null)
        {
            return false;
        }

        foreach (var label in labels)
        {
            if (HasEncoded(label.Key))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Checks whether a character stays readable in an encoded name.</summary>
    /// <param name="value">One UTF-16 unit.</param>
    /// <returns>Whether the character is not escaped.</returns>
    private static bool IsKept(char value) => value == '_' || (value != Marker && char.IsLetterOrDigit(value));

    /// <summary>Checks whether a label is already the word that a statement uses for it.</summary>
    /// <param name="name">Column label.</param>
    /// <returns>Whether the label is an ordinary word or an encoded name.</returns>
    private static bool IsLabel(string name) => (IsEncoded(name) && IsSingle(name)) || (IsPlain(name) && !Reserved.Contains(name));

    /// <summary>Checks whether a name can be written without quotes.</summary>
    /// <param name="name">Written name.</param>
    /// <returns>Whether the name is an ordinary word.</returns>
    private static bool IsPlain(string name)
    {
        if (name.Length == 0 || (name[0] != '_' && !char.IsLetter(name[0])))
        {
            return false;
        }

        foreach (var value in name)
        {
            if (!IsKept(value) && value != SqlSchemaNames.Separator)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Checks whether a statement reads its quoted names itself.</summary>
    /// <param name="sql">Statement.</param>
    /// <param name="tokens">Statement tokens.</param>
    /// <returns>Whether the statement stays unchanged.</returns>
    private static bool IsOpaque(string sql, List<SqlToken> tokens) => SqlTokens.Upper(sql, tokens[0]) switch
    {
        "DESC" or "DESCRIBE" => tokens[1].Kind == SqlTokenKind.Quoted,
        "CREATE" or "DROP" => DefinesMacroOrType(sql, tokens),
        var head => Opaque.Contains(head),
    };

    /// <summary>Checks whether a definition is a macro or a type.</summary>
    /// <param name="sql">Statement.</param>
    /// <param name="tokens">Statement tokens.</param>
    /// <returns>Whether the defined object is a macro or a type.</returns>
    private static bool DefinesMacroOrType(string sql, List<SqlToken> tokens)
    {
        var index = 1;
        while (SqlTokens.Upper(sql, tokens[index]) is "OR" or "REPLACE" or "TEMP" or "TEMPORARY")
        {
            index++;
        }

        return SqlTokens.Upper(sql, tokens[index]) is "MACRO" or "FUNCTION" or "TYPE";
    }

    /// <summary>Checks whether a parenthesis opens the fields of a composite type.</summary>
    /// <param name="sql">Statement.</param>
    /// <param name="tokens">Statement tokens.</param>
    /// <param name="open">Position of the parenthesis.</param>
    /// <returns>Whether the contents are type text.</returns>
    private static bool IsComposite(string sql, List<SqlToken> tokens, int open) =>
        Composites.Contains(SqlTokens.Upper(sql, tokens[open - 1]))
        && tokens[open + 1].Kind != SqlTokenKind.Open
        && SqlTokens.Upper(sql, tokens[open + 1]) is not ("SELECT" or "WITH" or "FROM" or "VALUES" or "TABLE");

    /// <summary>Checks whether a quoted token names an object, not a structure label or a collation.</summary>
    /// <param name="sql">Statement.</param>
    /// <param name="tokens">Statement tokens.</param>
    /// <param name="index">Position of the quoted token.</param>
    /// <returns>Whether the token can be lowered.</returns>
    private static bool IsName(string sql, List<SqlToken> tokens, int index)
    {
        const int empty = 2;
        var token = tokens[index];
        if (token.Length <= empty || (sql.AsSpan(token.Start, token.Length).Count('"') & 1) != 0)
        {
            return false;
        }

        var next = tokens[index + 1];
        var label = next.Length != 0 && sql[next.Start] == ':' && (next.Start + 1 == sql.Length || sql[next.Start + 1] != ':');
        return !label && (index == 0 || SqlTokens.Upper(sql, tokens[index - 1]) != "COLLATE");
    }

    /// <summary>Replaces one quoted token and keeps it apart from adjacent words.</summary>
    /// <param name="sql">Statement.</param>
    /// <param name="token">Quoted token.</param>
    /// <returns>The replacement.</returns>
    private static SqlEdit Edit(string sql, SqlToken token)
    {
        var word = Encode(SqlIdentifier.Decode(SqlTokens.Text(sql, token)));
        var end = token.Start + token.Length;
        var before = token.Start > 0 && IsWord(sql[token.Start - 1]) ? " " : string.Empty;
        var after = end < sql.Length && IsWord(sql[end]) ? " " : string.Empty;
        return new(token.Start, token.Length, $"{before}{word}{after}");
    }

    /// <summary>Checks whether text is one word or catalog key rather than an expression.</summary>
    /// <param name="text">Text with an encoded name.</param>
    /// <returns>Whether the text has no operator, parenthesis or space.</returns>
    private static bool IsSingle(string text)
    {
        foreach (var value in text)
        {
            if (!IsWord(value) && value != SqlSchemaNames.Separator)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Checks whether an adjacent character would join a word.</summary>
    /// <param name="value">Adjacent character.</param>
    /// <returns>Whether a space is needed.</returns>
    private static bool IsWord(char value) => value == '_' || char.IsLetterOrDigit(value);
}
