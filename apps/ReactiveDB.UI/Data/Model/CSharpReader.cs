// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.Data.Model;

/// <summary>Finds the columns of a table or query for generated C#.</summary>
internal static class CSharpReader
{
    /// <summary>Rows that tell the types of values.</summary>
    private const int ExaminedRows = 1000;

    /// <summary>Writes C# for a table or view.</summary>
    /// <param name="session">Source.</param>
    /// <param name="table">Definition.</param>
    /// <param name="cancellationToken">Stops the query.</param>
    /// <returns>C# text.</returns>
    internal static async Task<string> TableAsync(IDataSession session, TableModel table, CancellationToken cancellationToken)
    {
        var query = $"SELECT {SqlList.Join(table.Columns, column => session.Dialect.Column(column.Name))} FROM {session.Dialect.Relation(table.Item)}";
        var name = CSharpNames.Pascal(table.Item.Name);
        var used = new HashSet<string> { CSharpNames.Singular(name) };
        var examined = await ExamineAsync(session, query, cancellationToken).ConfigureAwait(false);
        var columns = new CSharpColumn[table.Columns.Count];
        for (var index = 0; index < columns.Length; index++)
        {
            var column = table.Columns[index];
            var (type, isMixed, hasMissing) = index < examined.Types.Length ? examined.Types[index] : default;
            var isKey = KeyContains(table, column.Name);
            var isAutomatic = column.Computed is not null || PortableDefault.IsAutomatic(table, column);
            var clr = isMixed ? CSharpTypes.Any : CSharpTypes.NameOf(type ?? CSharpTypes.Of(session.Dialect, column.Type));
            columns[index] = new(column.Name, CSharpNames.Property(column.Name, used), clr, hasMissing || !(column.Required || isKey), isAutomatic);
        }

        return new CSharpSample(session, name, columns, query, table.Item.Kind is CatalogKind.View ? null : table.Item).Write();
    }

    /// <summary>Writes C# for a query. Its first rows tell the types.</summary>
    /// <param name="session">Source.</param>
    /// <param name="name">Name of the rows.</param>
    /// <param name="query">Query.</param>
    /// <param name="cancellationToken">Stops the query.</param>
    /// <returns>C# text.</returns>
    internal static async Task<string> QueryAsync(IDataSession session, string name, string query, CancellationToken cancellationToken)
    {
        var plural = CSharpNames.Pascal(name);
        var used = new HashSet<string> { CSharpNames.Singular(plural) };
        var (names, types) = await ExamineAsync(session, query, cancellationToken).ConfigureAwait(false);
        var columns = new CSharpColumn[names.Length];
        for (var index = 0; index < columns.Length; index++)
        {
            var (type, isMixed, hasMissing) = types[index];
            columns[index] = new(names[index], CSharpNames.Property(names[index], used), isMixed ? CSharpTypes.Any : CSharpTypes.NameOf(type), hasMissing, false);
        }

        return new CSharpSample(session, plural, columns, query.Trim().TrimEnd(';'), null).Write();
    }

    /// <summary>Reports whether a column belongs to the primary key.</summary>
    /// <param name="table">Table.</param>
    /// <param name="column">Column name.</param>
    /// <returns>Whether its value is never missing.</returns>
    private static bool KeyContains(TableModel table, string column)
    {
        foreach (var key in table.Keys)
        {
            if (key.IsPrimary && NameList.Contains(key.Columns, column))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Adds the type of a value to those of earlier rows.</summary>
    /// <param name="known">Earlier rows.</param>
    /// <param name="type">Type of the value, or null when it is missing.</param>
    /// <returns>Combined types.</returns>
    private static (Type? Type, bool IsMixed, bool HasMissing) Combine((Type? Type, bool IsMixed, bool HasMissing) known, Type? type)
    {
        var isOther = known.Type is not null && type is not null && type != known.Type;
        return (known.Type ?? type, known.IsMixed || isOther, known.HasMissing || type is null);
    }

    /// <summary>Finds the type of a value.</summary>
    /// <param name="session">Source.</param>
    /// <param name="value">Value.</param>
    /// <returns>Its type, or null when it is missing. Providers have no type for numbers with many digits.</returns>
    private static Type? TypeOf(IDataSession session, object? value) => value is ExactDecimal && session.Dialect != SqlDialects.Native ? typeof(decimal) : value?.GetType();

    /// <summary>Reads the types of values in the first rows.</summary>
    /// <param name="session">Source.</param>
    /// <param name="query">Query.</param>
    /// <param name="cancellationToken">Stops the query.</param>
    /// <returns>Column names, and for each column its type, whether rows have different types and whether a value is missing.</returns>
    private static async Task<(string[] Names, (Type? Type, bool IsMixed, bool HasMissing)[] Types)> ExamineAsync(IDataSession session, string query, CancellationToken cancellationToken)
    {
        var result = await session.ExecuteAsync(query, cancellationToken).ConfigureAwait(false);
        if (result.Rows is not { } rows)
        {
            return ([], []);
        }

        var types = Array.Empty<(Type? Type, bool IsMixed, bool HasMissing)>();
        var count = 0;
        await foreach (var row in rows.Rows.WithCancellation(cancellationToken).ConfigureAwait(false))
        {
            Array.Resize(ref types, Math.Max(types.Length, row.Length));
            for (var index = 0; index < types.Length; index++)
            {
                types[index] = Combine(types[index], index < row.Length ? TypeOf(session, row[index]) : null);
            }

            count++;
            if (count == ExaminedRows)
            {
                break;
            }
        }

        var names = rows.Columns.Current;
        Array.Resize(ref types, names.Length);
        return (names, types);
    }
}
