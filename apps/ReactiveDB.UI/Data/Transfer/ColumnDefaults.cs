// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Runtime.CompilerServices;
using ReactiveDB.UI.Data.Editing;
using ReactiveDB.UI.Data.Native;
using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.Data.Transfer;

/// <summary>Keeps the default values of a copied table, and the numbers that its source gives to new rows.</summary>
internal static class ColumnDefaults
{
    /// <summary>Words that take the next number of a sequence, in the forms of ReactiveDB, PostgreSQL and SQL Server.</summary>
    private static readonly string[] Sequences = ["nextval(", "NEXT VALUE FOR"];

    /// <summary>Reports whether the source numbers new rows in a column.</summary>
    /// <param name="column">Column of the source, or null.</param>
    /// <returns>Whether it is an identity column or takes its default from a sequence.</returns>
    internal static bool IsNumbered(ColumnModel? column) =>
        column?.IsIdentity is true || Array.Exists(Sequences, word => column?.Default?.Contains(word, StringComparison.OrdinalIgnoreCase) is true);

    /// <summary>Reports whether the destination can number new rows in a column. Most sources allow only one such column, which is the key.</summary>
    /// <param name="key">Primary key of the new table.</param>
    /// <param name="column">Column of the new table.</param>
    /// <param name="provider">Relational adapter of the destination, or null for ReactiveDB.</param>
    /// <returns>Whether numbers can be assigned.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static bool CanNumber(string[] key, ImportColumn column, ProviderDialect? provider) =>
        key is [var only] && only == column.Name && ColumnFormats.For(provider, column.Type).Kind is ValueKind.Integer;

    /// <summary>Selects a default that every source reads in the same way.</summary>
    /// <param name="value">Default of the source, or null.</param>
    /// <param name="type">Type of the column in the destination.</param>
    /// <param name="provider">Relational adapter of the destination, or null for ReactiveDB.</param>
    /// <returns>A plain number for a column of numbers, a plain text for a column of text that can have a default, or null.</returns>
    internal static string? Portable(string? value, string type, ProviderDialect? provider)
    {
        // SQL Server puts every default in parentheses, and PostgreSQL repeats the type behind every text.
        if (SqlExpression.Unwrap(value) is not { } text)
        {
            return null;
        }

        var cast = text.LastIndexOf("'::", StringComparison.Ordinal);
        text = SqlDefault.WithoutNational(cast < 0 ? text : text[..(cast + 1)]);
        if (!SqlDefault.IsConstant(text) || !IsKept(text, type, provider))
        {
            return null;
        }

        return provider == ProviderDialect.SqlServer && !System.Text.Ascii.IsValid(text) ? $"N{text}" : text;
    }

    /// <summary>Creates sequences that continue after the stored rows of a ReactiveDB table, which has no identity columns.</summary>
    /// <param name="session">Destination.</param>
    /// <param name="table">Table whose identity columns must be numbered.</param>
    /// <param name="cancellationToken">Stops the work.</param>
    /// <returns>Statements that create the sequences, and the table with their defaults.</returns>
    internal static async Task<(DesignStep[] Steps, TableModel Table)> ContinueAsync(IDataSession session, TableModel table, CancellationToken cancellationToken)
    {
        var steps = new List<DesignStep>();
        ColumnModel[] columns = [.. table.Columns];
        for (var index = 0; index < columns.Length; index++)
        {
            var column = columns[index];
            if (!column.IsIdentity)
            {
                continue;
            }

            var used = NativeWords.Set();
            foreach (var known in await ValuesAsync(session, "SELECT sequence_name FROM reactivedb_sequences()", cancellationToken).ConfigureAwait(false))
            {
                _ = used.Add((string)known!);
            }

            var largest = await ValuesAsync(session, $"SELECT max({session.Dialect.Column(column.Name)}) FROM {session.Dialect.Relation(table.Item)}", cancellationToken).ConfigureAwait(false);
            var start = Math.Max(0, Convert.ToInt64(largest is [{ } number] ? number : 0, CultureInfo.InvariantCulture)) + 1;
            var name = UniqueNames.Add(used, SqlName.Simple($"{table.Item.Name}_{column.Name}_seq", "numbers"), SqlName.MaximumLength);
            steps.AddRange(session.Dialect.Create(new SchemaObject(new(CatalogKind.Sequence, name)) { Sequence = new(start) }));
            columns[index] = column with { IsIdentity = false, Default = $"nextval({SqlName.Literal(name)})" };
        }

        return ([.. steps], table with { Columns = columns });
    }

    /// <summary>Reports whether a constant has the kind of its column and the same form in every source.</summary>
    /// <param name="text">Constant.</param>
    /// <param name="type">Type of the column in the destination.</param>
    /// <param name="provider">Relational adapter of the destination, or null for ReactiveDB.</param>
    /// <returns>Whether it can be the default of the column.</returns>
    private static bool IsKept(string text, string type, ProviderDialect? provider) => ColumnFormats.For(provider, type).Kind switch
    {
        ValueKind.Integer or ValueKind.Number or ValueKind.Real => char.IsAsciiDigit(text[^1]) && !text.Contains('e', StringComparison.OrdinalIgnoreCase),
        ValueKind.Text => text[0] == '\'' && !text.Contains('\\', StringComparison.Ordinal) && CanHaveText(type, provider),
        _ => false,
    };

    /// <summary>Reports whether a column of text can have a default. MySQL allows it only for limited lengths.</summary>
    /// <param name="type">Type of the column.</param>
    /// <param name="provider">Relational adapter, or null for ReactiveDB.</param>
    /// <returns>Whether a default is possible.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool CanHaveText(string type, ProviderDialect? provider) => provider != ProviderDialect.MySql || type.Contains("char", StringComparison.OrdinalIgnoreCase);

    /// <summary>Reads a query with one column.</summary>
    /// <param name="session">Source.</param>
    /// <param name="sql">Query.</param>
    /// <param name="cancellationToken">Stops the work.</param>
    /// <returns>Values.</returns>
    private static async Task<List<object?>> ValuesAsync(IDataSession session, string sql, CancellationToken cancellationToken)
    {
        var values = new List<object?>();
        var rows = await TransferSource.FromQueryAsync(session, nameof(values), sql, null, cancellationToken).ConfigureAwait(false);
        await foreach (var row in rows.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            values.Add(row[0]);
        }

        return values;
    }
}
