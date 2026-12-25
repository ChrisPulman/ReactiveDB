// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Guides;
using ReactiveDB.UI.Data.Schema;
using ReactiveDB.UI.Shell;

namespace ReactiveDB.UI.Features.Guides.Tasks;

/// <summary>Tasks that search, take apart and join texts.</summary>
internal static class TextTasks
{
    /// <summary>Value name of the searched words.</summary>
    private const string Words = "words";

    /// <summary>Value name of the text columns.</summary>
    private const string Parts = "parts";

    /// <summary>Value name of the choice between rows with all words and rows with any of them.</summary>
    private const string Match = "match";

    /// <summary>Value of the choice for rows with any of the words.</summary>
    private const string AnyWord = "any";

    /// <summary>Value name of a text column.</summary>
    private const string Column = "column";

    /// <summary>Value name of the kind of pattern.</summary>
    private const string Kind = "kind";

    /// <summary>Value name of the pattern.</summary>
    private const string Pattern = "pattern";

    /// <summary>Value name of the choice between all rows and matching rows.</summary>
    private const string Matching = "matching";

    /// <summary>Value name of the text between two parts.</summary>
    private const string Separator = "separator";

    /// <summary>Button that creates the index for a search.</summary>
    private const string CreateIndex = "Create the search index";

    /// <summary>Text between two parts of a combined text.</summary>
    private const string Pause = " … ";

    /// <summary>Characters shown before a found word.</summary>
    private const int Before = 40;

    /// <summary>Characters shown of a text.</summary>
    private const int Excerpt = 160;

    /// <summary>Columns that are searched at first.</summary>
    private const int FirstColumns = 3;

    /// <summary>Largest number of found rows.</summary>
    private const int Largest = 200;

    /// <summary>Patterns for common texts.</summary>
    private static readonly FormChoice[] Patterns =
    [
        new("Email address", "[A-Za-z0-9._%+-]+@[A-Za-z0-9.-]+[.][A-Za-z]{2,}"),
        new("Number", "-?[0-9]+([.][0-9]+)?"),
        new("Web address", "https?://[^ ]+"),
        new("Date such as 2024-01-31", "[0-9]{4}-[0-9]{2}-[0-9]{2}"),
        new("Word with capital letters", "[A-Z]{2,}"),
        new("My own pattern", string.Empty),
    ];

    /// <summary>Gets the tasks.</summary>
    internal static IReadOnlyList<GuideTask> All { get; } =
    [
        new("search-text", "Search texts", "Finds rows by words in their texts, the best matches first, and marks the words.", GuideTopic.Texts, SearchFields, Search)
            { Words = "full text index fts bm25 snippet highlight find" },
        new("extract-pattern", "Take a pattern out of texts", "Gets email addresses, numbers or other patterns out of longer texts.", GuideTopic.Texts, ExtractFields, Extract)
            { Words = "regular expression regex extract parse", Flavors = SqlFlavor.Native | SqlFlavor.PostgreSql | SqlFlavor.MySql },
        new("split-text", "Split texts into rows", "Makes one row for each part of a text such as a list with commas.", GuideTopic.Texts, SplitFields, Split)
            { Words = "string split separate comma list tags" },
        new("combine-text", "Combine rows into one text", "Joins the texts of each group into a list with commas.", GuideTopic.Texts, CombineFields, Combine)
            { Words = "string aggregate concat join listagg" },
    ];

    /// <summary>Describes the choices of a search.</summary>
    /// <param name="form">Form.</param>
    /// <returns>The fields.</returns>
    private static FormField[] SearchFields(GuideForm form) =>
    [
        FormField.Text(Words, "Words to find") with
        {
            IsRequired = true,
            Help = $"Rows are found by these words. Capital letters make no difference{(form.Source.Flavor is SqlFlavor.Sqlite ? ", except those with accents" : string.Empty)}.",
        },
        FormField.Choice(Match, "Find rows with", new("all words", "all"), new("any of the words", AnyWord)),
        form.TableField(ColumnUse.Text, ColumnUse.Key),
        form.ColumnsField(Parts, "Search in", ColumnUse.Text, FirstColumns),
        form.ColumnField(TaskFields.Order, "Show the row by", ColumnUse.Key),
    ];

    /// <summary>Writes a search.</summary>
    /// <param name="form">Form.</param>
    /// <param name="values">Values.</param>
    /// <returns>The query.</returns>
    /// <exception cref="ArgumentException">No word is entered.</exception>
    private static GuideScript Search(GuideForm form, FormValues values)
    {
        var words = values.Text(Words).Split(' ', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 0)
        {
            throw new ArgumentException("Enter the words to find.");
        }

        var table = form.Model(values);
        var columns = GuideForm.Selected(values, Parts);
        var key = form.Value(values, TaskFields.Order);
        var text = Joined(form, columns);
        var isAny = words.Length != 1 && values.Text(Match) is AnyWord;
        var searched = isAny ? $"{string.Join(SqlList.Comma, words[..^1])} or {words[^1]}" : QuestionText.List(words);
        var meaning = $"Rows of {table.Item.Name} with {searched} in {QuestionText.List(columns)}.";
        return form.Source.Flavor switch
        {
            SqlFlavor.Native => SearchIndex(form, table, columns, key, text, words, isAny) with { Meaning = meaning },
            SqlFlavor.PostgreSql => SearchWords(form, table, key, text, words, isAny) with { Meaning = meaning },
            _ => SearchParts(form, table, key, text, words, isAny) with { Meaning = meaning },
        };
    }

    /// <summary>Writes the texts of several columns as one text.</summary>
    /// <param name="form">Form.</param>
    /// <param name="columns">Columns.</param>
    /// <returns>The SQL expression.</returns>
    private static string Joined(GuideForm form, IReadOnlyList<string> columns)
    {
        var texts = new List<string>();
        foreach (var column in columns)
        {
            if (texts.Count != 0)
            {
                texts.Add(form.Literal(Pause));
            }

            texts.Add($"coalesce({form.Parts.Text(form.Read(column))}, '')");
        }

        return texts.Count == 1 ? texts[0] : form.Parts.Concat([.. texts]);
    }

    /// <summary>Writes a search with the full-text index of ReactiveDB.</summary>
    /// <param name="form">Form.</param>
    /// <param name="table">Table.</param>
    /// <param name="columns">Searched columns.</param>
    /// <param name="key">Column that identifies a row.</param>
    /// <param name="text">Searched text.</param>
    /// <param name="words">Words.</param>
    /// <param name="isAny">Whether one of the words is enough.</param>
    /// <returns>The query and the script that creates the index.</returns>
    private static GuideScript SearchIndex(GuideForm form, TableModel table, IReadOnlyList<string> columns, string key, string text, string[] words, bool isAny)
    {
        if (!form.Source.CanWrite
            || table is not { Item: { Kind: CatalogKind.Table, Database: null, Schema: null or NativeNames.DefaultSchema }, RowKey: [var single] }
            || !AreSimple(form, [table.Item.Name, single, .. columns]))
        {
            // Only tables of the main schema with one key column and simple names can get an index, and not in a read-only database. Every row is read instead.
            return SearchParts(form, table, key, text, words, isAny);
        }

        // The index has no signs, so a sign between two words would match nothing.
        var searched = Array.FindAll(words, static word => Array.Exists(word.ToCharArray(), char.IsLetterOrDigit));
        Require.That(searched.Length != 0, "Enter the words to find. The search index of a table has no signs.");
        var options = $"fields := {form.Literal(string.Join(',', columns))}{(isAny ? ", conjunctive := false" : string.Empty)}";
        var score = $"fts_main_{table.Item.Name}.match_bm25({single}, {form.Literal(string.Join(' ', searched))}, {options})";
        var sql = $"""
            SELECT {key}, {Marked(form, words, isAny)}{form.As("Text")}, round(found_score, 2){form.As("Relevance")}
            FROM (
                SELECT {key}, {score} AS found_score, {text} AS found_text
                FROM {form.Source.Dialect.Relation(table.Item)}) AS q
            WHERE found_score IS NOT NULL
            """;
        var names = SqlList.Join([table.Item.Name, single, .. columns], form.Literal);
        return new(string.Empty, sql)
        {
            Order = $"ORDER BY found_score DESC, {key}\nLIMIT {SqlParts.Whole(Largest)}",
            CanBeView = false,
            Reads = [table],
            Repair = new(
                CreateIndex,
                [
                    new(
                        "No full-text index",
                        $"{table.Item.Name} has no search index yet. Create it once for the selected columns. It stays current, and each later change of the table takes a little longer.",
                        CreateIndex),
                    new(
                        "Expected distinct indexed full-text columns",
                        $"The search index of {table.Item.Name} does not have all selected columns. Select other columns, or replace the index. The new one has no ignored words and no other options.",
                        "Replace the search index"),
                ],
                $"PRAGMA create_fts_index({names}, overwrite=1);"),
        };
    }

    /// <summary>Reports whether every name can be written without quotes.</summary>
    /// <param name="form">Form.</param>
    /// <param name="names">Names.</param>
    /// <returns>Whether an index can use them.</returns>
    private static bool AreSimple(GuideForm form, ReadOnlySpan<string> names)
    {
        foreach (var name in names)
        {
            if (form.Read(name) != name)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Writes a search with the word forms of PostgreSQL.</summary>
    /// <param name="form">Form.</param>
    /// <param name="table">Table.</param>
    /// <param name="key">Column that identifies a row.</param>
    /// <param name="text">Searched text.</param>
    /// <param name="words">Words.</param>
    /// <param name="isAny">Whether one of the words is enough.</param>
    /// <returns>The query.</returns>
    private static GuideScript SearchWords(GuideForm form, TableModel table, string key, string text, string[] words, bool isAny)
    {
        var query = isAny
            ? $"({SqlList.Join(words, word => $"plainto_tsquery({form.Literal(word)})", " || ")})"
            : $"plainto_tsquery({form.Literal(string.Join(' ', words))})";
        var sql = $"""
            SELECT {key}, ts_headline(found_text, {query}, 'StartSel=[, StopSel=], MaxWords=25, MinWords=8'){form.As("Text")}, ts_rank(to_tsvector(found_text), {query}){form.As("Relevance")}
            FROM (
                SELECT {key}, {text} AS found_text
                FROM {form.Source.Dialect.Relation(table.Item)}) AS q
            WHERE to_tsvector(found_text) @@ {query}
            """;
        return new(string.Empty, sql) { Order = $"ORDER BY 3 DESC, 1\nLIMIT {SqlParts.Whole(Largest)}", Reads = [table] };
    }

    /// <summary>Writes a search that reads every row.</summary>
    /// <param name="form">Form.</param>
    /// <param name="table">Table.</param>
    /// <param name="key">Column that identifies a row.</param>
    /// <param name="text">Searched text.</param>
    /// <param name="words">Words.</param>
    /// <param name="isAny">Whether one of the words is enough. Rows with more of them come first then.</param>
    /// <returns>The query.</returns>
    private static GuideScript SearchParts(GuideForm form, TableModel table, string key, string text, string[] words, bool isAny)
    {
        var count = isAny ? $", {SqlList.Join(words, word => $"CASE WHEN {Position(form, word)} > 0 THEN 1 ELSE 0 END", " + ")}{form.As("Words found")}" : string.Empty;
        var sql = $"""
            SELECT {form.Parts.Top(Largest)}{key}, {Marked(form, words, isAny)}{form.As("Text")}{count}
            FROM (
                SELECT {key}, {text} AS found_text
                FROM {form.Source.Dialect.Relation(table.Item)}) AS q
            WHERE {SqlList.Join(words, word => $"{Position(form, word)} > 0", isAny ? " OR " : " AND ")}
            """;
        return new(string.Empty, sql) { Order = $"ORDER BY {(isAny ? "3 DESC, 1" : "1")}{form.Parts.Limit(Largest)}", Reads = [table] };
    }

    /// <summary>Makes the letters small that SQLite makes small, which are those without accents.</summary>
    /// <param name="word">Word.</param>
    /// <returns>The word as SQLite sees it in the text.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static string LowerAscii(string word) => string.Create(word.Length, word, static (letters, text) =>
    {
        for (var index = 0; index < letters.Length; index++)
        {
            letters[index] = char.IsAsciiLetterUpper(text[index]) ? char.ToLowerInvariant(text[index]) : text[index];
        }
    });

    /// <summary>Writes the position of a word in the text, without regard to capital letters.</summary>
    /// <param name="form">Form.</param>
    /// <param name="word">Word.</param>
    /// <returns>The SQL expression, which is zero without a match.</returns>
    private static string Position(GuideForm form, string word)
    {
        var literal = form.Literal(form.Source.Flavor is SqlFlavor.Sqlite ? LowerAscii(word) : word.ToLowerInvariant());
        return form.Source.Flavor switch
        {
            SqlFlavor.Native => $"strpos(lower(found_text), {literal})",
            SqlFlavor.SqlServer => $"CHARINDEX({literal}, lower(found_text))",
            _ => $"instr(lower(found_text), {literal})",
        };
    }

    /// <summary>Writes the part of the text around the first word that it contains, with the word in brackets.</summary>
    /// <param name="form">Form.</param>
    /// <param name="words">Words.</param>
    /// <param name="isAny">Whether the text can lack some of the words.</param>
    /// <returns>The SQL expression.</returns>
    private static string Marked(GuideForm form, string[] words, bool isAny)
    {
        var cut = form.Parts.Substring;
        var (near, whole) = (SqlParts.Whole(Before), SqlParts.Whole(Excerpt));
        var cases = new List<string>();
        foreach (var word in isAny ? words : words[..1])
        {
            var place = Position(form, word);
            var length = SqlParts.Whole(word.Length);
            var start = $"CASE WHEN {place} > {near} THEN {place} - {near} ELSE 1 END";
            var before = $"{cut}(found_text, {start}, CASE WHEN {place} > {near} THEN {near} ELSE {place} - 1 END)";
            var marked = form.Parts.Concat(before, "'['", $"{cut}(found_text, {place}, {length})", "']'", $"{cut}(found_text, {place} + {length}, {whole})");
            cases.Add($"WHEN {place} > 0 THEN {marked}");
        }

        return $"CASE {string.Join(' ', cases)} ELSE {cut}(found_text, 1, {whole}) END";
    }

    /// <summary>Describes the choices of a pattern.</summary>
    /// <param name="form">Form.</param>
    /// <returns>The fields.</returns>
    private static FormField[] ExtractFields(GuideForm form) =>
    [
        form.TableField(ColumnUse.Text),
        form.ColumnField(Column, "Texts in", ColumnUse.Text),
        FormField.Choice(Kind, "Take out", Patterns),
        FormField.Text(Pattern, "Pattern", "[0-9]+") with
        {
            IsRequired = true,
            Help = form.Source.Flavor is SqlFlavor.MySql ? "A regular expression. Everything that it matches is taken out." : "A regular expression. A part in parentheses is taken out alone.",
            IsVisible = static values => values.Text(Kind).Length == 0,
        },
        FormField.Check(Matching, "Only rows that contain it", true),
    ];

    /// <summary>Reports whether a pattern has a part in parentheses that is taken out alone.</summary>
    /// <param name="pattern">Regular expression.</param>
    /// <returns>Whether one of its parentheses is neither escaped, nor a character to find, nor the start of a group without a result.</returns>
    private static bool HasPart(string pattern)
    {
        var isSet = false;
        for (var index = 0; index < pattern.Length; index++)
        {
            switch (pattern[index])
            {
                case '\\':
                {
                    index++;
                    break;
                }

                case '[' or ']':
                {
                    isSet = pattern[index] == '[';
                    break;
                }

                case '(' when !isSet && !pattern.AsSpan(index).StartsWith("(?"):
                {
                    return true;
                }

                default:
                {
                    break;
                }
            }
        }

        return false;
    }

    /// <summary>Writes the extraction of a pattern.</summary>
    /// <param name="form">Form.</param>
    /// <param name="values">Values.</param>
    /// <returns>The query.</returns>
    /// <exception cref="ArgumentException">No pattern is entered.</exception>
    private static GuideScript Extract(GuideForm form, FormValues values)
    {
        var isOwn = values.Text(Kind).Length == 0;
        var pattern = isOwn ? values.Text(Pattern) : values.Text(Kind);
        if (pattern.Length == 0)
        {
            throw new ArgumentException("Enter a pattern.");
        }

        var table = form.Model(values);
        var rows = new PlainRows(form, table);
        var column = rows.Value(values, Column);
        var literal = form.Literal(pattern);

        // The parentheses of the prepared patterns only repeat a part, which PostgreSQL has to be told.
        var hasPart = isOwn && HasPart(pattern);
        var match = form.Source.Flavor switch
        {
            SqlFlavor.Native => $"nullif(regexp_extract({column}, {literal}, {(hasPart ? "1" : "0")}), '')",
            SqlFlavor.MySql => $"nullif(regexp_substr({column}, {form.Literal($"(?-i){pattern}")}), '')",
            _ when hasPart => $"(regexp_match({column}, {literal}))[1]",
            _ => $"substring({column} FROM {form.Literal($"({(isOwn ? pattern : pattern.Replace("(", "(?:", StringComparison.Ordinal))})")})",
        };
        var name = GuideForm.Free(table, "Found");
        var sql = $"SELECT {rows.All("t")}, {match}{form.As(name)}\nFROM {rows.From} AS t";
        if (values.Flag(Matching))
        {
            sql = $"{sql}\nWHERE {match} IS NOT NULL";
        }

        return new($"Rows of {table.Item.Name} with the first match of the pattern in {form.Name(values, Column)}.", sql) { Reads = [table] };
    }

    /// <summary>Describes the choices of a split.</summary>
    /// <param name="form">Form.</param>
    /// <returns>The fields.</returns>
    private static FormField[] SplitFields(GuideForm form) =>
    [
        form.TableField(ColumnUse.Text),
        form.ColumnField(Column, "Texts in", ColumnUse.Text),
        FormField.Text(Separator, "Separated by", ",") with { IsRequired = true, KeepsSpaces = true },
        form.ColumnsField(Parts, "Columns that stay", ColumnUse.Key, 1),
    ];

    /// <summary>Writes a split. SQLite, MySQL and MariaDB read the parts from a JSON list.</summary>
    /// <param name="form">Form.</param>
    /// <param name="values">Values.</param>
    /// <returns>The query.</returns>
    /// <exception cref="ArgumentException">No separator is entered.</exception>
    private static GuideScript Split(GuideForm form, FormValues values)
    {
        var separator = values.Text(Separator);
        if (separator.Length == 0)
        {
            throw new ArgumentException("Enter the text between two parts.");
        }

        var table = form.Model(values);
        var column = form.Value(values, Column);
        var kept = GuideForm.Selected(values, Parts);
        var literal = form.Literal(separator);
        var escaped = form.Literal(separator.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("\"", "\\\"", StringComparison.Ordinal));
        var from = form.From(values);
        var stays = SqlList.Join(kept, name => $"t.{form.Read(name)}");
        var name = form.As(GuideForm.Free(table, "Part"));
        const string next = "'\",\"'";
        var sql = form.Source.Flavor switch
        {
            SqlFlavor.Native => $"""
                SELECT {SqlList.Join(kept, form.Read)}, trim(split_part_text){name}
                FROM (
                    SELECT {SqlList.Join(kept, form.Read)}, unnest(string_split({column}, {literal})) AS split_part_text
                    FROM {from}
                    WHERE {column} IS NOT NULL) AS q
                """,
            SqlFlavor.PostgreSql => $"SELECT {stays}, trim(p.part){name}\nFROM {from} AS t\nCROSS JOIN LATERAL unnest(string_to_array(t.{column}, {literal})) AS p(part)",
            SqlFlavor.SqlServer => $"""
                SELECT {stays}, trim(p.value){name}
                FROM {from} AS t
                CROSS APPLY OPENJSON(CONCAT('["', REPLACE(STRING_ESCAPE(t.{column}, 'json'), {escaped}, {next}), '"]')) AS p
                WHERE t.{column} IS NOT NULL
                """,
            SqlFlavor.MySql => $"""
                SELECT {stays}, trim(p.part){name}
                FROM {from} AS t
                CROSS JOIN JSON_TABLE(CONCAT('[', REPLACE(JSON_QUOTE(t.{column}), {escaped}, {next}), ']'), '$[*]' COLUMNS (part TEXT PATH '$')) AS p
                """,
            _ => $"""
                SELECT {stays}, trim(p.value){name}
                FROM {from} AS t
                CROSS JOIN json_each('[' || replace(json_quote(t.{column}), {escaped}, {next}) || ']') AS p
                WHERE t.{column} IS NOT NULL
                """,
        };
        return new($"One row for each part of {form.Name(values, Column)}.", sql) { Order = "ORDER BY 1", Reads = [table] };
    }

    /// <summary>Describes the choices of a combination.</summary>
    /// <param name="form">Form.</param>
    /// <returns>The fields.</returns>
    private static FormField[] CombineFields(GuideForm form) =>
    [
        form.TableField(ColumnUse.Text, ColumnUse.Group),
        form.ColumnField(Column, "Combine", ColumnUse.Text),
        form.ColumnField(TaskFields.Group, "One text for each", ColumnUse.Group, true),
        FormField.Text(Separator, "Separated by", ", ") with { KeepsSpaces = true },
    ];

    /// <summary>Writes a combination.</summary>
    /// <param name="form">Form.</param>
    /// <param name="values">Values.</param>
    /// <returns>The query.</returns>
    private static GuideScript Combine(GuideForm form, FormValues values)
    {
        var column = form.Value(values, Column);
        var separator = form.Literal(values.Text(Separator));
        var group = GuideForm.Has(values, TaskFields.Group) ? form.Value(values, TaskFields.Group) : null;
        var from = form.From(values);
        var text = form.Source.Flavor switch
        {
            SqlFlavor.Sqlite => $"group_concat({column}, {separator})",
            SqlFlavor.MySql => $"group_concat({column} ORDER BY {column} SEPARATOR {separator})",
            SqlFlavor.SqlServer => $"STRING_AGG(CAST({column} AS nvarchar(max)), {separator}) WITHIN GROUP (ORDER BY {column})",
            _ => $"string_agg({form.Parts.Text(column)}, {separator} ORDER BY {column})",
        };

        // MySQL cuts texts after 1,024 bytes without a failure unless the statement asks for more.
        var hint = form.Source.Flavor is SqlFlavor.MySql ? "/*+ SET_VAR(group_concat_max_len = 4294967295) */ " : string.Empty;

        // SQLite joins the texts in the order in which it reads them.
        var source = form.Source.Flavor is SqlFlavor.Sqlite ? $"(SELECT * FROM {from} ORDER BY {column})" : from;
        var key = group is null ? string.Empty : $"{group}{form.As(form.Name(values, TaskFields.Group))}, ";
        var sql = $"SELECT {hint}{key}count({column}){form.As("Number of texts")}, {text}{form.As("Texts")}\nFROM {source}{(group is null ? string.Empty : $"\nGROUP BY {group}")}";
        return new($"All texts of {form.Name(values, Column)}{(group is null ? string.Empty : $" for each {form.Name(values, TaskFields.Group)}")} in one text.", sql)
        {
            Order = group is null ? string.Empty : "ORDER BY 1",
            Reads = [form.Model(values)],
        };
    }
}
