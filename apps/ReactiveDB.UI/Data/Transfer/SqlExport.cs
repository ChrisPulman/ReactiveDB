// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text;
using ReactiveDB.UI.Data.Editing;
using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.Data.Transfer;

/// <summary>Writes tables as SQL statements that create them again.</summary>
internal static class SqlExport
{
    /// <summary>Rows in one statement.</summary>
    private const int GroupRows = 500;

    /// <summary>Characters in one statement, which stays below the limits of servers.</summary>
    private const int GroupSize = 200_000;

    /// <summary>Encoding of the file.</summary>
    private static readonly UTF8Encoding Utf8 = new(false);

    /// <summary>Writes a script.</summary>
    /// <param name="tables">Tables, those that others refer to first.</param>
    /// <param name="options">Options of the file.</param>
    /// <param name="stream">Destination.</param>
    /// <param name="cancellationToken">Stops the work.</param>
    /// <returns>No remark.</returns>
    internal static async Task<string?> WriteAsync(IReadOnlyList<TransferRows> tables, ExportOptions options, Stream stream, CancellationToken cancellationToken)
    {
        var writer = new StreamWriter(stream, Utf8, -1, true);
        await using var closing = writer.ConfigureAwait(false);
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var indexNames = new IndexNames(false);
        foreach (var table in tables)
        {
            var name = UniqueNames.Add(names, SafeName(table.Name, options.Provider));
            var target = TableCopy.Model(table, new(CatalogKind.Table, name), options.Provider, indexNames);
            if (options.HasDefinition)
            {
                foreach (var step in TableCopy.Create(options.Provider, target))
                {
                    await writer.WriteAsync($"{step.Sql};\n".AsMemory(), cancellationToken).ConfigureAwait(false);
                }
            }

            await WriteRowsAsync(writer, table, target, options, cancellationToken).ConfigureAwait(false);
        }

        return null;
    }

    /// <summary>Selects the name of a table. The name of a file loses its extension.</summary>
    /// <param name="name">Name of the source.</param>
    /// <param name="provider">Relational adapter of the destination, or null for ReactiveDB.</param>
    /// <returns>Name.</returns>
    private static string SafeName(string name, ProviderDialect? provider)
    {
        var stem = ExportFormat.ForPath(name) is not null && Files.FileCompression.Stem(name) is { Length: > 0 } part ? part : name;
        return provider is null ? NativeNames.Nearest(stem, "exported") : stem;
    }

    /// <summary>Appends the values of one row.</summary>
    /// <param name="text">Statement.</param>
    /// <param name="dialect">SQL writer.</param>
    /// <param name="row">Values.</param>
    /// <param name="formats">Rules of the columns that receive them.</param>
    /// <param name="columns">Columns that receive them.</param>
    private static void Append(StringBuilder text, ISqlDialect dialect, object?[] row, ColumnFormat[] formats, IReadOnlyList<ColumnModel> columns)
    {
        for (var index = 0; index < row.Length; index++)
        {
            var converted = ValueCast.To(row[index], formats[index], CultureInfo.InvariantCulture);
            _ = text.Append(index == 0 ? string.Empty : ", ").Append(dialect.Literal(converted.IsValid ? converted.Value : row[index], columns[index].Type));
        }

        _ = text.Append(')');
    }

    /// <summary>Writes INSERT statements.</summary>
    /// <param name="writer">Destination.</param>
    /// <param name="rows">Rows.</param>
    /// <param name="target">Table that receives them.</param>
    /// <param name="options">Options of the file.</param>
    /// <param name="cancellationToken">Stops the work.</param>
    /// <returns>Work that completes after the last row.</returns>
    private static async Task WriteRowsAsync(StreamWriter writer, TransferRows rows, TableModel target, ExportOptions options, CancellationToken cancellationToken)
    {
        var dialect = TypeMap.Dialect(options.Provider);
        var formats = new ColumnFormat[target.Columns.Count];
        var names = new string[formats.Length];
        for (var index = 0; index < formats.Length; index++)
        {
            formats[index] = ColumnFormats.For(options.Provider, target.Columns[index].Type);
            names[index] = dialect.Declared(target.Columns[index].Name);
        }

        var text = new StringBuilder("INSERT INTO ").Append(dialect.Relation(target.Item)).Append(" (").AppendJoin(", ", names).Append(") VALUES\n");
        var start = text.Length;
        var count = 0;
        await foreach (var row in rows.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            _ = text.Append(count == 0 ? "(" : ",\n(");
            Append(text, dialect, row, formats, target.Columns);
            count++;
            if (count < GroupRows && text.Length < GroupSize)
            {
                continue;
            }

            await writer.WriteAsync(text.Append(";\n"), cancellationToken).ConfigureAwait(false);
            text.Length = start;
            count = 0;
        }

        if (count != 0)
        {
            await writer.WriteAsync(text.Append(";\n"), cancellationToken).ConfigureAwait(false);
        }
    }
}
