// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Results;
using ReactiveDB.UI.Data.Schema;
using ReactiveDB.UI.State;
using ReactiveDB.UI.State.Code;

namespace ReactiveDB.UI.Data.Stored;

/// <summary>Turns the rows of a query into a table, or its text into a view.</summary>
/// <param name="target">Source that receives the table or view.</param>
/// <param name="name">Name of the table or view.</param>
/// <param name="schema">Its schema, or null for the default one.</param>
internal sealed class NewTable(IDataSession target, string name, string? schema)
{
    /// <summary>Digits of the largest exact number in ReactiveDB and SQL Server.</summary>
    private const int Digits = 38;

    /// <summary>Digits of the largest exact number in MySQL and MariaDB.</summary>
    private const int MySqlDigits = 65;

    /// <summary>Gets the table.</summary>
    internal CatalogItem Item { get; } = new(CatalogKind.Table, name, schema);

    /// <summary>Finds the only query of a script, which a source can use in a table or view.</summary>
    /// <param name="syntax">Language of the script.</param>
    /// <param name="sql">Script.</param>
    /// <returns>The query without its semicolon, or null when the script is anything else.</returns>
    internal static string? QueryOf(CodeSyntax syntax, string sql)
    {
        if (syntax.Language is CodeLanguage.Plain || CodeStatements.Split(syntax, sql) is not [var statement])
        {
            return null;
        }

        var query = sql[statement.Start..statement.End].TrimEnd().TrimEnd(';');
        return CodeStatements.Tokens(syntax, query) is [var first, ..] && (first.Is(query, "SELECT") || first.Is(query, "WITH")) ? query : null;
    }

    /// <summary>Writes the statement that creates the table inside the source.</summary>
    /// <param name="query">Query of the same source.</param>
    /// <returns>The statement, or null when the source has none that accepts every query.</returns>
    internal string? Script(string query) => CodeSyntax.For(target).Language is CodeLanguage.SqlServer ? null : $"CREATE TABLE {target.Dialect.Relation(Item)} AS\n{query}\n";

    /// <summary>Writes the statement that creates a view.</summary>
    /// <param name="query">Query of the same source.</param>
    /// <returns>The script.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal string ViewScript(string query) =>
        target.Dialect.Script(target.Dialect.Create(new TableModel(Item with { Kind = CatalogKind.View }, [], [], [], [], []) { Definition = query }));

    /// <summary>Copies rows of any source into the new table. A failure leaves no table.</summary>
    /// <param name="rows">Complete rows, which are read again when the table needs the decimals of its numbers.</param>
    /// <param name="progress">Receives the number of stored rows.</param>
    /// <param name="cancellationToken">Undoes the work.</param>
    /// <returns>The number of stored rows.</returns>
    /// <exception cref="InputException">The columns are unknown.</exception>
    internal async Task<long> StoreAsync(IRowSource rows, IProgress<long> progress, CancellationToken cancellationToken)
    {
        await using var shape = await RowShape.InferAsync(new(rows.Columns, rows.ScanAsync(0, rows.Count, cancellationToken)), cancellationToken).ConfigureAwait(false);
        if (shape.Names.Length == 0)
        {
            throw new InputException("The query returned no rows, so the columns of the new table are unknown.");
        }

        var names = target is NativeSession ? SqlName.SimpleAll(shape.Names) : shape.Names;
        var types = await TypesAsync(rows, shape.Types, cancellationToken).ConfigureAwait(false);
        var columns = new ColumnModel[names.Length];
        for (var index = 0; index < columns.Length; index++)
        {
            columns[index] = new(names[index], types[index]);
        }

        return await target.StoreAsync(new(Item, StoreMode.Create, columns, []), shape, progress, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Counts the digits after the decimal separator that keep every number of a column unchanged.</summary>
    /// <param name="rows">Rows.</param>
    /// <param name="columns">Number of columns.</param>
    /// <param name="cancellationToken">Stops reading.</param>
    /// <returns>The digits of each column.</returns>
    private static async Task<int[]> ScalesAsync(IRowSource rows, int columns, CancellationToken cancellationToken)
    {
        var scales = new int[columns];
        await foreach (var row in rows.ScanAsync(0, rows.Count, cancellationToken).ConfigureAwait(false))
        {
            for (var column = 0; column < Math.Min(row.Length, columns); column++)
            {
                if (RowShape.Normalize(row[column]) is decimal number)
                {
                    scales[column] = Math.Max(scales[column], number.Scale);
                }
            }
        }

        return scales;
    }

    /// <summary>Selects the types of the new columns.</summary>
    /// <param name="rows">Rows.</param>
    /// <param name="types">Types of the values.</param>
    /// <param name="cancellationToken">Stops reading.</param>
    /// <returns>The declared types. An empty one leaves the choice to the source.</returns>
    private async Task<string[]> TypesAsync(IRowSource rows, Type[] types, CancellationToken cancellationToken)
    {
        var names = Array.ConvertAll(types, type => target is NativeSession ? NativeSession.TypeNames.For(type) : string.Empty);
        var digits = CodeSyntax.For(target).Language switch
        {
            CodeLanguage.Native or CodeLanguage.SqlServer => Digits,
            CodeLanguage.MySql => MySqlDigits,
            _ => 0,
        };
        if (digits == 0 || !Array.Exists(types, static type => type == typeof(decimal)))
        {
            return names;
        }

        // These sources round a number to the decimals of its column without a warning.
        var scales = await ScalesAsync(rows, types.Length, cancellationToken).ConfigureAwait(false);
        for (var column = 0; column < names.Length; column++)
        {
            names[column] = types[column] == typeof(decimal) ? $"DECIMAL({digits},{scales[column]})" : names[column];
        }

        return names;
    }
}
