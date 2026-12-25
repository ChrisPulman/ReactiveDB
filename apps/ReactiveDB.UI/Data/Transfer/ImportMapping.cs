// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using ReactiveDB.UI.Data.Editing;
using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.Data.Transfer;

/// <summary>Finds the destination of every source column.</summary>
internal static class ImportMapping
{
    /// <summary>Name that usually belongs to a key.</summary>
    private const string KeyName = "id";

    /// <summary>Type of SQL Server for the bytes of a row version.</summary>
    private const string VersionBytes = "binary(8)";

    /// <summary>Digits of a number that SQLite never changes.</summary>
    private const int SqliteDigits = 15;

    /// <summary>Ways to compare names, from strict to tolerant.</summary>
    private static readonly Func<string, string, bool>[] Comparisons =
    [
        static (left, right) => left == right,
        static (left, right) => left.Equals(right, StringComparison.OrdinalIgnoreCase),
        static (left, right) => Plain(left) is { Length: > 0 } plain && plain == Plain(right),
    ];

    /// <summary>Describes the columns of a new table.</summary>
    /// <param name="rows">Rows to import.</param>
    /// <param name="culture">How dates and numbers are written.</param>
    /// <param name="provider">Adapter of the destination, or null for ReactiveDB.</param>
    /// <param name="keepsTypes">Whether the source has the same adapter, so that its types can be used as they are.</param>
    /// <returns>Columns.</returns>
    internal static ImportColumn[] ForNew(RawRows rows, CultureInfo culture, ProviderDialect? provider, bool keepsTypes = false)
    {
        var formats = rows.Formats(culture);
        if (provider == ProviderDialect.Sqlite && rows.Table is null)
        {
            Shorten(formats, rows);
        }

        var names = Names(rows.Columns, provider, rows.Table is not null);
        var keyed = TableCopy.Keyed(rows.Table);
        var columns = new ImportColumn[formats.Length];
        for (var index = 0; index < columns.Length; index++)
        {
            var source = rows.Columns[index].Name;
            var isKey = IsKey(rows, index);
            var type = keepsTypes && IsShared(formats[index]) ? TypeOf(rows.Table?.Column(source)) : null;
            var column = new ImportColumn(index, source, names[index], type ?? string.Empty, true, isKey);
            columns[index] = type is null ? Suggest(column, formats[index], provider, keyed.Contains(source)) : column;
        }

        return columns;
    }

    /// <summary>Finds the columns of an existing table by name, or by position when no name fits. The same name wins over a similar one.</summary>
    /// <param name="rows">Rows to import.</param>
    /// <param name="table">Destination.</param>
    /// <returns>Columns. The name of a column without a destination is empty.</returns>
    internal static ImportColumn[] ForExisting(RawRows rows, TableModel table)
    {
        var targets = Writable(table);
        var used = new HashSet<string>(StringComparer.Ordinal);
        var found = new ColumnModel?[rows.Columns.Count];
        foreach (var isSame in Comparisons)
        {
            for (var index = 0; index < found.Length; index++)
            {
                var name = rows.Columns[index].Name;
                found[index] ??= targets.Find(column => !used.Contains(column.Name) && isSame(column.Name, name));
                _ = found[index] is { } target && used.Add(target.Name);
            }
        }

        var byPosition = used.Count == 0 && targets.Count == found.Length;
        var columns = new ImportColumn[found.Length];
        for (var index = 0; index < columns.Length; index++)
        {
            columns[index] = Create(index, rows.Columns[index].Name, byPosition ? targets[index] : found[index], table);
        }

        return columns;
    }

    /// <summary>Selects the original names, or names that ReactiveDB accepts.</summary>
    /// <param name="columns">Columns.</param>
    /// <param name="provider">Adapter of the destination, or null for ReactiveDB.</param>
    /// <param name="isTable">Whether the names come from a table and are kept when possible. Names from files avoid reserved words.</param>
    /// <returns>Different names.</returns>
    internal static string[] Names(IReadOnlyList<TransferColumn> columns, ProviderDialect? provider, bool isTable)
    {
        var names = new string[columns.Count];
        for (var index = 0; index < names.Length; index++)
        {
            var name = columns[index].Name;
            names[index] = provider is null && !(isTable && NativeNames.CanDeclare(name)) ? NativeNames.Nearest(name, $"column{index + 1}") : name;
        }

        return UniqueNames.For(names);
    }

    /// <summary>Selects the name of a copied table.</summary>
    /// <param name="name">Name in the source.</param>
    /// <param name="provider">Adapter of the destination, or null for ReactiveDB.</param>
    /// <returns>The same name when the destination accepts it.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static string Name(string name, ProviderDialect? provider) => provider is null && !NativeNames.CanDeclare(name) ? NativeNames.Nearest(name, "copied") : name;

    /// <summary>Lists the columns that accept values.</summary>
    /// <param name="table">Table.</param>
    /// <returns>Columns that the table does not compute.</returns>
    internal static List<ColumnModel> Writable(TableModel table)
    {
        var columns = new List<ColumnModel>(table.Columns.Count);
        foreach (var column in table.Columns)
        {
            if (!column.IsWritten)
            {
                columns.Add(column);
            }
        }

        return columns;
    }

    /// <summary>Selects the type of a new column. A key can need another one, because some servers do not accept long texts there.</summary>
    /// <param name="column">Column without a type.</param>
    /// <param name="format">Format of its values.</param>
    /// <param name="provider">Adapter of the destination, or null for ReactiveDB.</param>
    /// <param name="isKeyed">Whether a key or an index of the source has the column.</param>
    /// <returns>The column with its type and the types to choose from when the user changes the key.</returns>
    private static ImportColumn Suggest(ImportColumn column, ColumnFormat format, ProviderDialect? provider, bool isKeyed)
    {
        var plain = TypeMap.For(format, provider, isKeyed);
        var limited = TypeMap.For(format, provider, true);
        return column with { Type = column.IsKey ? limited : plain, Suggested = plain == limited ? null : (plain, limited) };
    }

    /// <summary>Limits exact numbers to the digits that SQLite keeps, because a longer type would be stored as text.</summary>
    /// <param name="formats">Forms of the columns, which come from values and not from declared types.</param>
    /// <param name="rows">Rows.</param>
    private static void Shorten(ColumnFormat[] formats, RawRows rows)
    {
        for (var index = 0; index < formats.Length; index++)
        {
            if (formats[index] is { Kind: ValueKind.Number } number && rows.DigitsOf(index, number.Scale) <= SqliteDigits)
            {
                formats[index] = StoredFormats.Number(SqliteDigits, number.Scale);
            }
        }
    }

    /// <summary>Connects a source column with a destination.</summary>
    /// <param name="position">Position in the source.</param>
    /// <param name="source">Name in the source.</param>
    /// <param name="target">Destination, or null.</param>
    /// <param name="table">Table.</param>
    /// <returns>Column.</returns>
    private static ImportColumn Create(int position, string source, ColumnModel? target, TableModel table) =>
        new(position, source, target?.Name ?? string.Empty, target?.Type ?? string.Empty, target is not null, target is not null && Array.IndexOf([.. table.RowKey], target.Name) >= 0);

    /// <summary>Removes the differences between common ways of writing a name.</summary>
    /// <param name="name">Name.</param>
    /// <returns>Letters and digits in lower case.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static string Plain(string name)
    {
        var letters = Array.FindAll(name.ToCharArray(), char.IsLetterOrDigit);
        return new string(letters).ToUpperInvariant();
    }

    /// <summary>Selects the type that keeps the values of a column. The server alone writes a row version, so its copy holds the bytes.</summary>
    /// <param name="column">Column, or null.</param>
    /// <returns>Type, or null.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static string? TypeOf(ColumnModel? column) => column?.Type is ColumnModel.RowVersion ? VersionBytes : column?.Type;

    /// <summary>Reports whether every source with the same adapter knows a type. Types that a user defined exist in one database only.</summary>
    /// <param name="format">Rules of the type.</param>
    /// <returns>Whether the type is built in.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static bool IsShared(ColumnFormat format) => format.IsBuiltIn || format.Kind is not (ValueKind.Choice or ValueKind.Converted);

    /// <summary>Finds the key of a table, or suggests one for other rows.</summary>
    /// <param name="rows">Rows.</param>
    /// <param name="column">Position.</param>
    /// <returns>Whether the column identifies rows.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static bool IsKey(RawRows rows, int column) => rows.Table is { } table
        ? Array.IndexOf([.. table.RowKey], rows.Columns[column].Name) >= 0
        : rows.Columns[column].Name.Equals(KeyName, StringComparison.OrdinalIgnoreCase) && IsUnique(rows.Sample, column);

    /// <summary>Reports whether the sampled values of a column can identify rows.</summary>
    /// <param name="rows">Sampled rows.</param>
    /// <param name="column">Position.</param>
    /// <returns>Whether the values are present and different.</returns>
    private static bool IsUnique(IReadOnlyList<RawRow> rows, int column)
    {
        var seen = new HashSet<object>();
        foreach (var row in rows)
        {
            if (row.Problem is null && (row.Values[column] is not { } value || !seen.Add(value)))
            {
                return false;
            }
        }

        return seen.Count != 0;
    }
}
