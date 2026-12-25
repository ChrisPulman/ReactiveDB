// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.Data.Guides;

/// <summary>Writes a query that turns documents into rows and columns.</summary>
/// <param name="parts">Writer of expressions.</param>
internal sealed class JsonSql(SqlParts parts)
{
    /// <summary>Name of the rows of the table within the query.</summary>
    internal const string Rows = "s";

    /// <summary>Name of the elements within the query.</summary>
    private const string Elements = "j";

    /// <summary>Writes a value of a document.</summary>
    /// <param name="document">SQL expression with the document.</param>
    /// <param name="path">Place of the value.</param>
    /// <param name="isNumber">Whether the value is a number.</param>
    /// <returns>The SQL expression, which has no value when the place does not exist.</returns>
    internal string Value(string document, string path, bool isNumber)
    {
        var place = parts.Dialect.Literal(JsonPaths.Write(path));
        return parts.Flavor switch
        {
            SqlFlavor.Sqlite => $"json_extract({document}, {place})",
            SqlFlavor.PostgreSql => Typed($"CAST({document} AS jsonb) #>> {parts.Dialect.Literal(JsonPaths.WriteList(path))}", isNumber),
            SqlFlavor.MySql => Typed($"nullif(json_unquote(json_extract({document}, {place})), 'null')", isNumber),
            SqlFlavor.SqlServer => Typed($"JSON_VALUE({document}, {place})", isNumber),
            _ => Typed($"json_extract_string({document}, {place})", isNumber),
        };
    }

    /// <summary>Writes the elements of a list beside the rows of the table.</summary>
    /// <param name="document">SQL expression with the document.</param>
    /// <param name="list">Place of the list.</param>
    /// <param name="values">Places of the values within an element, and whether they are numbers.</param>
    /// <returns>The source that follows the table, and one expression for each value.</returns>
    internal (string Source, IReadOnlyList<string> Values) Unfold(string document, string list, IReadOnlyList<(string Path, bool IsNumber)> values)
    {
        var place = parts.Dialect.Literal(JsonPaths.Write(list));
        const string element = $"{Elements}.value";
        return parts.Flavor switch
        {
            // The full key reads objects again from the document, because the element itself can be a text that is no document.
            SqlFlavor.Sqlite => (
                $"\nCROSS JOIN json_each({document}, {place}) AS {Elements}",
                SqlList.Map(values, value => $"json_extract({document}, {Elements}.fullkey || {parts.Dialect.Literal(JsonPaths.Write(value.Path)[1..])})")),
            SqlFlavor.PostgreSql => (
                $"\nCROSS JOIN LATERAL jsonb_path_query(CAST({document} AS jsonb), {parts.Dialect.Literal($"{JsonPaths.Write(list)}[*]")}) AS {Elements}(value)",
                SqlList.Map(values, value => Value(element, value.Path, value.IsNumber))),
            SqlFlavor.MySql => (
                $"\nCROSS JOIN JSON_TABLE({document}, {parts.Dialect.Literal($"{JsonPaths.Write(list)}[*]")} COLUMNS ({Columns(values)})) AS {Elements}",
                SqlList.Map(values, value => $"{Elements}.v{SqlParts.Whole(IndexOf(values, value))}")),
            SqlFlavor.SqlServer => (
                $"\nCROSS APPLY OPENJSON({document}, {place}) AS {Elements}",
                SqlList.Map(values, value => value.Path == JsonPaths.Root ? Typed(element, value.IsNumber) : Value(element, value.Path, value.IsNumber))),
            _ => (
                $"\nCROSS JOIN json_each({document}, {place}) AS {Elements}",
                SqlList.Map(values, value => Value(element, value.Path, value.IsNumber))),
        };
    }

    /// <summary>Finds a value.</summary>
    /// <param name="values">Values.</param>
    /// <param name="wanted">Value.</param>
    /// <returns>The position.</returns>
    private static int IndexOf(IReadOnlyList<(string Path, bool IsNumber)> values, (string Path, bool IsNumber) wanted)
    {
        var index = 0;
        while (values[index] != wanted)
        {
            index++;
        }

        return index;
    }

    /// <summary>Writes the columns of a table of elements for MySQL and MariaDB.</summary>
    /// <param name="values">Values.</param>
    /// <returns>Column definitions.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private string Columns(IReadOnlyList<(string Path, bool IsNumber)> values) =>
        SqlList.Join(values, value => $"v{SqlParts.Whole(IndexOf(values, value))} {(value.IsNumber ? "DOUBLE" : "TEXT")} PATH {parts.Dialect.Literal(JsonPaths.Write(value.Path))}");

    /// <summary>Turns the text of a value into a number.</summary>
    /// <param name="text">SQL expression.</param>
    /// <param name="isNumber">Whether the value is a number.</param>
    /// <returns>The SQL expression.</returns>
    private string Typed(string text, bool isNumber) => isNumber
        ? parts.Flavor switch
        {
            SqlFlavor.SqlServer => $"TRY_CAST({text} AS float)",
            SqlFlavor.PostgreSql => $"CAST({text} AS numeric)",
            _ => $"CAST({text} AS DOUBLE)",
        }
        : text;
}
