// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.Data.Model;

/// <summary>Writes a C# file with a record and the methods that read, add and observe its rows.</summary>
/// <param name="session">Source.</param>
/// <param name="name">Name of the class with the methods, such as Customers.</param>
/// <param name="columns">Columns.</param>
/// <param name="query">Query that returns the columns in their order.</param>
/// <param name="table">Table for new rows, or null for a query.</param>
internal sealed class CSharpSample(IDataSession session, string name, IReadOnlyList<CSharpColumn> columns, string query, CatalogItem? table)
{
    /// <summary>Quotation marks around a text that needs no changes.</summary>
    private const int RawQuotes = 3;

    /// <summary>Longest line of parameters.</summary>
    private const int LineLength = 120;

    /// <summary>Spaces before the lines of a statement.</summary>
    private const int StatementIndent = 8;

    /// <summary>Spaces before the lines of an argument.</summary>
    private const int ArgumentIndent = 12;

    /// <summary>End of a statement.</summary>
    private const string End = ";\n";

    /// <summary>Name of the record.</summary>
    private readonly string _row = CSharpNames.Singular(name);

    /// <summary>The file.</summary>
    private readonly StringBuilder _text = new();

    /// <summary>Gets a value indicating whether the source is a ReactiveDB database.</summary>
    private bool IsNative => session.Dialect == SqlDialects.Native;

    /// <summary>Writes the file.</summary>
    /// <returns>C# text.</returns>
    internal string Write()
    {
        var properties = string.Join(", ", SqlList.Map(columns, static column => $"{column.Declared} {column.Property}"));
        var isLong = properties.Length + _row.Length > LineLength;
        _ = _text.Append(IsNative
            ? "using ReactiveDB;\nusing ReactiveUI.Primitives;\n\n"
            : "using System.Data.Common;\nusing ReactiveDB;\n\n");
        _ = _text.Append("/// <summary>A row of ").Append(System.Security.SecurityElement.Escape(table?.Name) ?? "the query").Append(".</summary>\n")
            .Append("internal sealed record ").Append(_row).Append('(')
            .Append(isLong ? $"\n    {properties.Replace(", ", ",\n    ", StringComparison.Ordinal)}" : properties).Append(");\n\n")
            .Append("/// <summary>Reads").Append(table is null ? string.Empty : " and adds").Append(" rows.</summary>\n")
            .Append("internal static class ").Append(name).Append("\n{\n");
        if (IsNative)
        {
            WriteNative();
        }
        else
        {
            WriteProvider();
        }

        return _text.Append("}\n").ToString();
    }

    /// <summary>Writes a C# text.</summary>
    /// <param name="value">Value.</param>
    /// <param name="indent">Spaces before the lines of a raw literal.</param>
    /// <returns>An ordinary literal, or a raw one when the value has quotation marks, backslashes or lines.</returns>
    private static string Literal(string value, int indent = StatementIndent)
    {
        if (value.AsSpan().IndexOfAny("\"\\\r\n") < 0)
        {
            return $"\"{value}\"";
        }

        var quotes = RawQuotes;
        while (value.Contains(new string('"', quotes), StringComparison.Ordinal))
        {
            quotes++;
        }

        var mark = new string('"', quotes);
        var line = $"\n{new string(' ', indent)}";
        return $"{mark}{line}{value.Trim().ReplaceLineEndings(line)}{line}{mark}";
    }

    /// <summary>Lists the columns that an insert fills.</summary>
    /// <returns>Columns without those that the source fills.</returns>
    private List<CSharpColumn> Entered()
    {
        var entered = new List<CSharpColumn>(columns.Count);
        foreach (var column in columns)
        {
            if (!column.IsAutomatic)
            {
                entered.Add(column);
            }
        }

        return entered;
    }

    /// <summary>Writes the statement that adds a row.</summary>
    /// <param name="entered">Filled columns.</param>
    /// <param name="parameter">Writes a parameter.</param>
    /// <returns>SQL text.</returns>
    private string Insert(List<CSharpColumn> entered, Func<CSharpColumn, string> parameter)
    {
        var names = string.Join(", ", entered.ConvertAll(column => session.Dialect.Column(column.Name)));
        return $"INSERT INTO {session.Dialect.Relation(table!)} ({names}) VALUES ({string.Join(", ", entered.ConvertAll(column => parameter(column)))})";
    }

    /// <summary>Writes the methods for a ReactiveDB database.</summary>
    private void WriteNative()
    {
        var entered = Entered();
        var hasInsert = table is not null && entered.Count != 0;
        var count = $"SELECT count(*) AS total FROM {(table is null ? $"({query.Trim().TrimEnd(';')}) AS rows" : session.Dialect.Relation(table))}";
        if (hasInsert)
        {
            _ = _text.Append("    /// <summary>Statement that adds a row. It is parsed once.</summary>\n")
                .Append("    private static readonly SqlParameterTemplate Insert = SqlParameters.Prepare(").Append(Literal(Insert(entered, static _ => "?"))).Append(");\n\n");
        }

        _ = _text.Append("    /// <summary>Reads all rows of a version of the database.</summary>\n")
            .Append("    internal static IAsyncEnumerable<").Append(_row).Append("> ReadAsync(DatabaseSnapshot snapshot, CancellationToken cancellationToken) =>\n")
            .Append("        snapshot.QuerySql(").Append(Literal(query)).Append(", cancellationToken).Select(static row => new ").Append(_row).Append('(')
            .Append(Values(static (column, _) => $"({column.Declared})row[{Literal(column.Name)}]{(column.IsOptional ? string.Empty : "!")}")).Append("));\n\n");
        if (hasInsert)
        {
            _ = _text.Append("    /// <summary>Adds a row.</summary>\n")
                .Append("    internal static ValueTask<long> InsertAsync(ISqlExecutor database, ").Append(_row).Append(" row, CancellationToken cancellationToken) =>\n")
                .Append("        Insert.Bind([").Append(string.Join(", ", entered.ConvertAll(static column => $"row.{column.Property}"))).Append("]).ExecuteAsync(database, cancellationToken);\n\n");
        }

        _ = _text.Append("    /// <summary>Opens the database, reports every change of the number of rows, and lists the rows.</summary>\n")
            .Append("    internal static async Task SampleAsync(CancellationToken cancellationToken)\n    {\n")
            .Append("        await using var database = await DatabaseFile.OpenAsync(").Append(Literal(Path.IsPathRooted(session.Location) ? Path.GetFileName(session.Location) : "data.dbrx"))
            .Append(", new DatabaseSchema(), cancellationToken);\n")
            .Append("        using var changes = database.ObserveQuery(").Append(Literal(count)).Append(", cancellationToken)\n")
            .Append("            .Subscribe(static change => Console.WriteLine($\"Version {change.Version}: {change.Rows[0][\"total\"]} rows\"));\n")
            .Append("        await foreach (var row in ReadAsync(database.Current, cancellationToken))\n        {\n            Console.WriteLine(row);\n        }\n    }\n");
    }

    /// <summary>Writes the methods for a server or another file format.</summary>
    private void WriteProvider()
    {
        _ = _text.Append("    /// <summary>Reads all rows.</summary>\n")
            .Append("    internal static IAsyncEnumerable<").Append(_row).Append("> ReadAsync(RelationalDatabase database, CancellationToken cancellationToken) =>\n")
            .Append("        database.QuerySqlAsync(").Append(Literal(query)).Append(", null, static row => new ").Append(_row).Append('(')
            .Append(Values(Value)).Append("), cancellationToken);\n\n");
        var entered = Entered();
        if (table is not null && entered.Count != 0)
        {
            _ = _text.Append("    /// <summary>Adds a row.</summary>\n")
                .Append("    internal static Task<int> InsertAsync(RelationalDatabase database, ").Append(_row).Append(" row, CancellationToken cancellationToken) =>\n")
                .Append("        database.ExecuteSqlAsync(\n            ").Append(Literal(Insert(entered, static column => $"@{column.Property}"), ArgumentIndent))
                .Append(",\n            new Dictionary<string, object?>\n            {\n");
            foreach (var column in entered)
            {
                _ = _text.Append("                [\"@").Append(column.Property).Append("\"] = row.").Append(column.Property).Append(",\n");
            }

            _ = _text.Append("            },\n            cancellationToken);\n\n");
        }

        _ = _text.Append("    /// <summary>Lists the rows.</summary>\n")
            .Append("    /// <param name=\"connect\">Creates a closed connection of ").Append(session.Adapter).Append(".</param>\n")
            .Append("    /// <param name=\"cancellationToken\">Stops the query.</param>\n")
            .Append("    /// <returns>Completion of the list.</returns>\n")
            .Append("    internal static async Task SampleAsync(Func<DbConnection> connect, CancellationToken cancellationToken)\n    {\n")
            .Append("        var database = new RelationalDatabase(connect)").Append(End)
            .Append("        await foreach (var row in ReadAsync(database, cancellationToken))\n        {\n            Console.WriteLine(row);\n        }\n    }\n");

        string Value(CSharpColumn column, int index)
        {
            var value = CSharpTypes.Read(session.Dialect, column.Type, index);
            return column.IsOptional ? $"row.IsDBNull({index}) ? null : {value}" : value;
        }
    }

    /// <summary>Lists the arguments of the record.</summary>
    /// <param name="read">Reads a column.</param>
    /// <returns>Arguments, one in each line when there are many.</returns>
    private string Values(Func<CSharpColumn, int, string> read)
    {
        var values = new string[columns.Count];
        for (var index = 0; index < values.Length; index++)
        {
            values[index] = read(columns[index], index);
        }

        var line = string.Join(", ", values);
        return line.Length > LineLength ? $"\n            {string.Join(",\n            ", values)}" : line;
    }
}
