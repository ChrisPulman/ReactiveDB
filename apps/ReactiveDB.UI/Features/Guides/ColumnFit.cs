// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Editing;
using ReactiveDB.UI.Data.Guides;
using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.Features.Guides;

/// <summary>Decides how well columns suit the needs of a task.</summary>
internal static class ColumnFit
{
    /// <summary>The column cannot be used.</summary>
    internal const int None = 0;

    /// <summary>The column can be used.</summary>
    private const int Possible = 1;

    /// <summary>The column is a good choice.</summary>
    private const int Good = 2;

    /// <summary>The column is probably what the user wants.</summary>
    private const int Best = 3;

    /// <summary>Words in the names of columns that hold a moment as text.</summary>
    private static readonly string[] DateWords = ["date", "time", "_at", "day", "created", "updated"];

    /// <summary>Words in the names of columns with few different values.</summary>
    private static readonly string[] GroupWords = ["status", "type", "kind", "category", "city", "country", "region", "state", "group", "class", "gender", "department", "product"];

    /// <summary>Last words in the names of columns whose numbers are positions or years.</summary>
    private static readonly string[] PlaceWords = ["latitude", "longitude", "lat", "lon", "lng", "year"];

    /// <summary>Words in the names of columns that hold the key of the row above.</summary>
    private static readonly string[] SuperiorWords = ["parent", "manager", "superior", "supervisor", "boss", "leader", "reports_to"];

    /// <summary>Rates how well a table suits a task by its best column for every need.</summary>
    /// <param name="source">Source.</param>
    /// <param name="table">Table or view.</param>
    /// <param name="uses">Needs.</param>
    /// <returns>A higher number for a better choice, or <see cref="None"/> when no column suits one of the needs.</returns>
    internal static int Rate(GuideSource source, TableModel table, ReadOnlySpan<ColumnUse> uses)
    {
        var total = Possible;
        foreach (var use in uses)
        {
            var best = None;
            foreach (var column in table.Columns)
            {
                best = Math.Max(best, Score(source, table, column, use));
            }

            if (best == None)
            {
                return None;
            }

            total += best;
        }

        return total;
    }

    /// <summary>Rates a column.</summary>
    /// <param name="source">Source.</param>
    /// <param name="table">Table or view.</param>
    /// <param name="column">Column.</param>
    /// <param name="use">Need.</param>
    /// <returns>A higher number for a better choice, or <see cref="None"/>.</returns>
    internal static int Score(GuideSource source, TableModel table, ColumnModel column, ColumnUse use)
    {
        if (!IsUsable(source, column))
        {
            return None;
        }

        var known = Known(source, table, column, use);

        // Sources do not always tell the type of a calculated column of a view. The user decides then.
        return known == None && column.Type.Length == 0 && use is < ColumnUse.Document or ColumnUse.Merit ? Possible : known;
    }

    /// <summary>Reports whether the functions of the source accept the values of a column. Those of SQL Server refuse old types of text and types without an order.</summary>
    /// <param name="source">Source.</param>
    /// <param name="column">Column.</param>
    /// <returns>Whether a task can use it.</returns>
    internal static bool IsUsable(GuideSource source, ColumnModel column) => source.Flavor is not SqlFlavor.SqlServer || SqlServerTypes.IsComparable(column.Type);

    /// <summary>Tells what a table needs.</summary>
    /// <param name="use">Need.</param>
    /// <returns>The kind of column in words.</returns>
    internal static string Describe(ColumnUse use) => use switch
    {
        ColumnUse.Number => "a column with numbers",
        ColumnUse.Whole => "a column with whole numbers",
        ColumnUse.Date => "a column with dates",
        ColumnUse.Text => "a column with texts",
        ColumnUse.Document => "a column with documents",
        ColumnUse.Vector => "a column with vectors",
        ColumnUse.Shape or ColumnUse.Area or ColumnUse.Route => "a column with shapes",
        ColumnUse.Position => "a column with shapes, or columns with latitudes and longitudes",
        _ => "a suitable column",
    };

    /// <summary>Reports whether a column identifies rows or refers to another table.</summary>
    /// <param name="name">Column name.</param>
    /// <returns>Whether adding its values up makes no sense.</returns>
    internal static bool IsReference(string name) =>
        name.Equals("id", StringComparison.OrdinalIgnoreCase)
        || name.EndsWith("_id", StringComparison.OrdinalIgnoreCase)
        || name.EndsWith(" id", StringComparison.OrdinalIgnoreCase)
        || (name is [.., not (>= 'A' and <= 'Z'), 'I', 'd' or 'D']);

    /// <summary>Reports whether a column with numbers can hold an amount. Keys, positions on the earth and years cannot be added up.</summary>
    /// <param name="name">Column name.</param>
    /// <returns>Whether adding its values up can make sense.</returns>
    internal static bool IsAmount(string name)
    {
        if (IsReference(name))
        {
            return false;
        }

        foreach (var word in PlaceWords)
        {
            if (name.EndsWith(word, StringComparison.OrdinalIgnoreCase) && (name.Length == word.Length || !char.IsLetter(name[^(word.Length + 1)])))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Reports whether the values of a column divide the rows into kinds, and do not identify them.</summary>
    /// <param name="source">Source.</param>
    /// <param name="table">Table or view.</param>
    /// <param name="name">Column name.</param>
    /// <returns>Whether a total for each value says something.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static bool IsCategory(GuideSource source, TableModel table, string name) => !IsReference(name) && Score(source, table, table.Column(name)!, ColumnUse.Group) >= Good;

    /// <summary>Reports whether a column names the row above, such as the manager of an employee.</summary>
    /// <param name="name">Column name.</param>
    /// <returns>Whether the name tells so.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static bool IsSuperior(string name) => HasWord(name, SuperiorWords);

    /// <summary>Rates a column by its type and name.</summary>
    /// <param name="source">Source.</param>
    /// <param name="table">Table or view.</param>
    /// <param name="column">Column.</param>
    /// <param name="use">Need.</param>
    /// <returns>The rating.</returns>
    private static int Known(GuideSource source, TableModel table, ColumnModel column, ColumnUse use)
    {
        var kind = source.Format(column).Kind;
        return use switch
        {
            ColumnUse.Any => Possible,
            ColumnUse.Number => Number(kind, column.Name),
            ColumnUse.Whole => kind is ValueKind.Integer ? Prefer(IsKey(table, column.Name)) : None,
            ColumnUse.Date => Date(source, kind, column.Name),
            ColumnUse.Order => Date(source, kind, column.Name) is not None and var date ? date + Possible : Comparable(kind),
            ColumnUse.Merit => Merit(source, kind, column.Name),
            ColumnUse.Key => IsKey(table, column.Name) ? Best : Comparable(kind),
            ColumnUse.Text => kind is ValueKind.Text or ValueKind.Choice ? Prefer(kind is ValueKind.Text && !HasWord(column.Name, GroupWords)) : None,
            ColumnUse.Group => IsKey(table, column.Name) ? Comparable(kind) : Group(kind, column.Name),
            ColumnUse.Position => Position(source, table, column),
            _ => Special(source, column, kind, use),
        };
    }

    /// <summary>Rates values that make one row better than another. Keys can be compared, but say little about a row.</summary>
    /// <param name="source">Source.</param>
    /// <param name="kind">Kind of values.</param>
    /// <param name="name">Column name.</param>
    /// <returns>The rating.</returns>
    private static int Merit(GuideSource source, ValueKind kind, string name) =>
        QuestionColumns.IsNumber(kind) && IsAmount(name) ? Best : Math.Max(Date(source, kind, name), Comparable(kind));

    /// <summary>Rates columns with documents, shapes, vectors and coordinates.</summary>
    /// <param name="source">Source.</param>
    /// <param name="column">Column.</param>
    /// <param name="kind">Kind of values.</param>
    /// <param name="use">Need.</param>
    /// <returns>The rating.</returns>
    private static int Special(GuideSource source, ColumnModel column, ValueKind kind, ColumnUse use) => use switch
    {
        ColumnUse.Document => Document(source, kind, column.Name, column.Type.Equals("longtext", StringComparison.OrdinalIgnoreCase)),
        ColumnUse.Shape => Shape(source, column.Type, true),
        ColumnUse.Area => Shape(source, column.Type, HasWord(column.Name, ["area", "zone", "poly", "region", "bound", "district", "shape"])),
        ColumnUse.Route => Shape(source, column.Type, HasWord(column.Name, ["line", "route", "path", "road", "track", "street", "river"])),
        ColumnUse.Vector => IsVector(column.Type) ? Best : None,
        ColumnUse.Latitude => QuestionColumns.IsNumber(kind) && HasWord(column.Name, ["lat"]) ? Best : None,
        _ => QuestionColumns.IsNumber(kind) && HasWord(column.Name, ["lon", "lng"]) ? Best : None,
    };

    /// <summary>Rates columns with shapes. The tasks use the functions of ReactiveDB, which servers write in other ways.</summary>
    /// <param name="source">Source.</param>
    /// <param name="type">Declared type.</param>
    /// <param name="preferred">Whether the column is preferred.</param>
    /// <returns>The rating.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static int Shape(GuideSource source, string type, bool preferred) =>
        source.Flavor is SqlFlavor.Native && type.StartsWith("GEOMETRY", StringComparison.OrdinalIgnoreCase) ? Prefer(preferred) : None;

    /// <summary>Rates columns that tell where a row is.</summary>
    /// <param name="source">Source.</param>
    /// <param name="table">Table or view.</param>
    /// <param name="column">Column.</param>
    /// <returns>The rating. A latitude needs a longitude in the same table.</returns>
    private static int Position(GuideSource source, TableModel table, ColumnModel column)
    {
        if (Score(source, table, column, ColumnUse.Shape) != None)
        {
            return Possible;
        }

        if (Score(source, table, column, ColumnUse.Latitude) == None)
        {
            return None;
        }

        foreach (var other in table.Columns)
        {
            if (Score(source, table, other, ColumnUse.Longitude) != None)
            {
                return Best;
            }
        }

        return None;
    }

    /// <summary>Prefers some columns to others that can also be used.</summary>
    /// <param name="preferred">Whether the column is preferred.</param>
    /// <returns>The rating.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static int Prefer(bool preferred) => preferred ? Good : Possible;

    /// <summary>Rates numbers.</summary>
    /// <param name="kind">Kind of values.</param>
    /// <param name="name">Column name.</param>
    /// <returns>The rating.</returns>
    private static int Number(ValueKind kind, string name) => QuestionColumns.IsNumber(kind) ? Prefer(!IsReference(name)) : None;

    /// <summary>Rates dates. SQLite often keeps them in text columns.</summary>
    /// <param name="source">Source.</param>
    /// <param name="kind">Kind of values.</param>
    /// <param name="name">Column name.</param>
    /// <returns>The rating.</returns>
    private static int Date(GuideSource source, ValueKind kind, string name)
    {
        if (QuestionColumns.IsDate(kind))
        {
            return Good;
        }

        return source.Flavor is SqlFlavor.Sqlite && kind is ValueKind.Text && HasWord(name, DateWords) ? Possible : None;
    }

    /// <summary>Rates values that have an order.</summary>
    /// <param name="kind">Kind of values.</param>
    /// <returns>The rating.</returns>
    private static int Comparable(ValueKind kind) => kind is ValueKind.Binary or ValueKind.Json or ValueKind.Nested or ValueKind.Fixed or ValueKind.Converted ? None : Possible;

    /// <summary>Rates values that form groups.</summary>
    /// <param name="kind">Kind of values.</param>
    /// <param name="name">Column name.</param>
    /// <returns>The rating.</returns>
    private static int Group(ValueKind kind, string name)
    {
        if (Comparable(kind) is None)
        {
            return None;
        }

        var isCategory = kind is ValueKind.Choice or ValueKind.Boolean || (kind is ValueKind.Text && HasWord(name, GroupWords));
        return isCategory ? Best : Prefer(kind is ValueKind.Text || IsReference(name));
    }

    /// <summary>Rates documents.</summary>
    /// <param name="source">Source.</param>
    /// <param name="kind">Kind of values.</param>
    /// <param name="name">Column name.</param>
    /// <param name="isLong">Whether MySQL or MariaDB stores it like a document, which MariaDB declares as a long text.</param>
    /// <returns>The rating.</returns>
    private static int Document(GuideSource source, ValueKind kind, string name, bool isLong)
    {
        if (kind is ValueKind.Json)
        {
            return Best;
        }

        // Only PostgreSQL needs a declared document type. The other sources read documents from texts too.
        return kind is ValueKind.Text && source.Flavor is not SqlFlavor.PostgreSql ? Prefer(isLong || HasWord(name, ["json", "doc", "data", "payload", "detail"])) : None;
    }

    /// <summary>Reports whether a type is a list of numbers with a fixed length.</summary>
    /// <param name="type">Declared type.</param>
    /// <returns>Whether distances can be measured.</returns>
    private static bool IsVector(string type) => type.EndsWith(']') && !type.EndsWith("[]", StringComparison.Ordinal) && HasWord(type, ["float", "double", "real"]);

    /// <summary>Reports whether a column is the whole primary key.</summary>
    /// <param name="table">Table.</param>
    /// <param name="name">Column name.</param>
    /// <returns>Whether each value belongs to one row.</returns>
    private static bool IsKey(TableModel table, string name) => table.RowKey is [var key] && key == name;

    /// <summary>Reports whether a name contains one of some words.</summary>
    /// <param name="name">Column name.</param>
    /// <param name="words">Words.</param>
    /// <returns>Whether it does.</returns>
    private static bool HasWord(string name, ReadOnlySpan<string> words)
    {
        foreach (var word in words)
        {
            if (name.Contains(word, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }
}
