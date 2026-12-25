// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Frozen;

using Microsoft.Data.SqlClient;
using Microsoft.Data.Sqlite;
using MySqlConnector;
using Npgsql;
using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.Data.Editing;

/// <summary>Turns errors of relational sources into messages for the person who edits.</summary>
internal static class ServerErrors
{
    /// <summary>Number of the SQL Server error for a violated check or reference.</summary>
    private const int SqlServerConflict = 547;

    /// <summary>Number of the SQL Server error for a repeated key, whose message quotes the constraint.</summary>
    private const int SqlServerDuplicate = 2627;

    /// <summary>Number of the SQL Server error for a repeated value of a unique index without a constraint.</summary>
    private const int SqlServerDuplicateIndex = 2601;

    /// <summary>First SQL Server number for text that is not XML.</summary>
    private const int SqlServerXml = 9400;

    /// <summary>First number after those for text that is not XML.</summary>
    private const int SqlServerXmlEnd = 9500;

    /// <summary>SQL Server number of a failure inside a routine, which includes the conversion of text to a shape or a path.</summary>
    private const int SqlServerRoutine = 6522;

    /// <summary>Part of a message about the types of SQL Server that are .NET classes.</summary>
    private const string SqlServerTypeName = "Microsoft.SqlServer.Types";

    /// <summary>First number of errors that SQL Server triggers and procedures raise.</summary>
    private const int SqlServerUser = 50_000;

    /// <summary>Number of the MySQL error for a repeated key.</summary>
    private const int MySqlDuplicate = 1062;

    /// <summary>Number of the MySQL error for a row that others use.</summary>
    private const int MySqlUsed = 1451;

    /// <summary>Number of the MySQL error for a check, which quotes the constraint. MariaDB uses another number and quotes.</summary>
    private const int MySqlCheck = 3819;

    /// <summary>Kinds of PostgreSQL errors by their state.</summary>
    private static readonly FrozenDictionary<string, ServerFault> PostgreSqlFaults = new Dictionary<string, ServerFault>(StringComparer.Ordinal)
    {
        ["23505"] = ServerFault.Duplicate,
        ["23502"] = ServerFault.Required,
        ["23503"] = ServerFault.Reference,
        ["23514"] = ServerFault.Check,
        ["22001"] = ServerFault.TooLong,
        ["22003"] = ServerFault.OutOfRange,
        ["22008"] = ServerFault.OutOfRange,
        ["22P02"] = ServerFault.Invalid,
        ["22007"] = ServerFault.Invalid,
        ["42804"] = ServerFault.Invalid,
        ["428C9"] = ServerFault.Other,
        ["P0001"] = ServerFault.Other,
        ["23P01"] = ServerFault.Other,
    }.ToFrozenDictionary(StringComparer.Ordinal);

    /// <summary>Kinds of MySQL and MariaDB errors by their number.</summary>
    private static readonly FrozenDictionary<int, ServerFault> MySqlFaults = new Dictionary<int, ServerFault>
    {
        [MySqlDuplicate] = ServerFault.Duplicate,
        [1048] = ServerFault.Required,
        [1364] = ServerFault.Required,
        [MySqlUsed] = ServerFault.Reference,
        [1452] = ServerFault.Reference,
        [MySqlCheck] = ServerFault.Check,
        [4025] = ServerFault.Check,
        [1406] = ServerFault.TooLong,
        [1264] = ServerFault.OutOfRange,
        [1265] = ServerFault.Invalid,
        [1292] = ServerFault.Invalid,
        [1366] = ServerFault.Invalid,
        [1644] = ServerFault.Other,
    }.ToFrozenDictionary();

    /// <summary>Kinds of SQL Server errors by their number.</summary>
    private static readonly FrozenDictionary<int, ServerFault> SqlServerFaults = new Dictionary<int, ServerFault>
    {
        [SqlServerDuplicate] = ServerFault.Duplicate,
        [SqlServerDuplicateIndex] = ServerFault.Duplicate,
        [515] = ServerFault.Required,
        [2628] = ServerFault.TooLong,
        [8152] = ServerFault.TooLong,
        [8115] = ServerFault.OutOfRange,
        [220] = ServerFault.OutOfRange,
        [242] = ServerFault.OutOfRange,
        [244] = ServerFault.OutOfRange,
        [248] = ServerFault.OutOfRange,
        [206] = ServerFault.Invalid,
        [235] = ServerFault.Invalid,
        [241] = ServerFault.Invalid,
        [245] = ServerFault.Invalid,
        [537] = ServerFault.Invalid,
        [8114] = ServerFault.Invalid,
        [8169] = ServerFault.Invalid,
    }.ToFrozenDictionary();

    /// <summary>Kinds of SQLite errors by their extended number.</summary>
    private static readonly FrozenDictionary<int, ServerFault> SqliteFaults = new Dictionary<int, ServerFault>
    {
        [1555] = ServerFault.Duplicate,
        [2067] = ServerFault.Duplicate,
        [2579] = ServerFault.Duplicate,
        [1299] = ServerFault.Required,
        [787] = ServerFault.Reference,
        [275] = ServerFault.Check,
        [20] = ServerFault.Invalid,
        [3091] = ServerFault.Invalid,
        [18] = ServerFault.TooLong,
        [1811] = ServerFault.Other,
    }.ToFrozenDictionary();

    /// <summary>Classifies an error.</summary>
    /// <param name="error">Failure of a statement or of the commit.</param>
    /// <returns>The kind, or <see cref="ServerFault.None"/> when changing the row cannot solve the error.</returns>
    internal static ServerFault Classify(Exception error) => error switch
    {
        PostgresException server => PostgreSqlFaults.GetValueOrDefault(server.SqlState),
        MySqlException server => MySqlFaults.GetValueOrDefault(server.Number),
        SqliteException file => SqliteFaults.GetValueOrDefault(file.SqliteExtendedErrorCode),
        SqlException server => Classify(server),
        FormatException or InvalidCastException or OverflowException => ServerFault.Invalid,
        _ => ServerFault.None,
    };

    /// <summary>Explains a rejected change.</summary>
    /// <param name="error">Classified error.</param>
    /// <param name="fault">Its kind.</param>
    /// <param name="table">Table being changed.</param>
    /// <param name="change">Rejected change, or null when the source checked the changes only when they were committed.</param>
    /// <returns>The exception with the column when the source names it.</returns>
    internal static RowChangeException Explain(Exception error, ServerFault fault, TableModel table, PlannedChange? change)
    {
        var column = Column(error, table) ?? (fault is ServerFault.Invalid or ServerFault.OutOfRange ? NamedValue(error, table, change) : null);
        var (message, rejected) = fault switch
        {
            ServerFault.Duplicate => ConstraintText.Duplicate(UniqueColumns(error, table)),
            ServerFault.Required when column is not null => ConstraintText.Required(column),
            ServerFault.Check => ConstraintText.Check(table, Constraint(error)),
            ServerFault.Reference => Reference(error, table, change),
            ServerFault.TooLong => ConstraintText.TooLong(column ?? LongColumn(table, change)),
            ServerFault.OutOfRange => ConstraintText.OutOfRange(column),
            ServerFault.Invalid when column is not null => ConstraintText.Invalid(column, Detail(error)),
            _ => (error.Message, column),
        };
        return new(message, error) { Index = change?.Index ?? -1, Column = rejected };
    }

    /// <summary>Classifies an error of SQL Server.</summary>
    /// <param name="error">Error.</param>
    /// <returns>The kind, or <see cref="ServerFault.None"/>.</returns>
    private static ServerFault Classify(SqlException error) => error.Number switch
    {
        SqlServerConflict => error.Message.Contains("CHECK constraint", StringComparison.Ordinal) ? ServerFault.Check : ServerFault.Reference,
        SqlServerRoutine => error.Message.Contains(SqlServerTypeName, StringComparison.Ordinal) ? ServerFault.Invalid : ServerFault.None,
        >= SqlServerXml and < SqlServerXmlEnd => ServerFault.Invalid,
        >= SqlServerUser => ServerFault.Other,
        var number => SqlServerFaults.GetValueOrDefault(number),
    };

    /// <summary>Explains a violated reference between tables.</summary>
    /// <param name="error">Error.</param>
    /// <param name="table">Table being changed.</param>
    /// <param name="change">Rejected change, or null.</param>
    /// <returns>The message and the column.</returns>
    private static (string Message, string? Column) Reference(Exception error, TableModel table, PlannedChange? change)
    {
        if (error is MySqlException { Number: MySqlUsed } || change is { Kind: RowChangeKind.Delete })
        {
            return ConstraintText.StillUsed(Other(error, table));
        }

        if (ForeignKey(table, Constraint(error)) is not { } key)
        {
            return Other(error, table) is { } other ? ConstraintText.StillUsed(other) : ConstraintText.MissingParent(table, null);
        }

        var (message, column) = ConstraintText.MissingParent(table, key.Target.Name);
        return (message, key.Columns is [var single] ? single : column);
    }

    /// <summary>Finds the other table of a violated reference.</summary>
    /// <param name="error">Error.</param>
    /// <param name="table">Table being changed.</param>
    /// <returns>The name of the table with the reference, or null.</returns>
    private static string? Other(Exception error, TableModel table) => error switch
    {
        PostgresException { TableName: { } name } => name == table.Item.Name ? null : name,
        MySqlException { Number: MySqlUsed } when After(error.Message, "constraint fails (", ',') is { } path => path[(path.LastIndexOf('.') + 1)..].Trim('`'),
        SqlException when After(error.Message, "table \"", '"') is { } path => path[(path.LastIndexOf('.') + 1)..],
        _ => null,
    };

    /// <summary>Finds a reference by its name.</summary>
    /// <param name="table">Table.</param>
    /// <param name="name">Constraint name, or null.</param>
    /// <returns>The reference, or null.</returns>
    private static ForeignKeyModel? ForeignKey(TableModel table, string? name)
    {
        foreach (var key in table.ForeignKeys)
        {
            if (name is not null && key.Name == name)
            {
                return key;
            }
        }

        return null;
    }

    /// <summary>Finds the columns of a violated key.</summary>
    /// <param name="error">Error.</param>
    /// <param name="table">Table.</param>
    /// <returns>Columns, or an empty list when the source did not name them.</returns>
    private static IReadOnlyList<string> UniqueColumns(Exception error, TableModel table)
    {
        if (error is SqliteException)
        {
            // The message ends with a list such as "t.a, t.b".
            var names = error.Message[(error.Message.LastIndexOf(": ", StringComparison.Ordinal) + ": ".Length)..].TrimEnd('\'', '.').Split(", ");
            return Array.ConvertAll(names, static name => name[(name.LastIndexOf('.') + 1)..]);
        }

        if (Constraint(error) is not { } constraint)
        {
            return [];
        }

        var isPrimary = constraint is "PRIMARY" || constraint == $"{table.Item.Name}_pkey";
        foreach (var key in table.Keys)
        {
            if (key.Name == constraint || (isPrimary && key.IsPrimary))
            {
                return key.Columns;
            }
        }

        // MySQL names an unnamed unique constraint after its first column.
        return IndexColumns(table, constraint) ?? (table.Column(constraint) is null ? [] : [constraint]);
    }

    /// <summary>Finds the columns of a unique index.</summary>
    /// <param name="table">Table.</param>
    /// <param name="name">Name of the index.</param>
    /// <returns>Columns, or null when there is no such index or when it contains expressions.</returns>
    private static IReadOnlyList<string>? IndexColumns(TableModel table, string name)
    {
        foreach (var index in table.Indexes)
        {
            if (index.IsUnique && index.Name == name && Array.TrueForAll([.. index.Parts], part => table.Column(part) is not null))
            {
                return index.Parts;
            }
        }

        return null;
    }

    /// <summary>Finds the name of a violated constraint.</summary>
    /// <param name="error">Error.</param>
    /// <returns>The name, the condition of a SQLite check, or null.</returns>
    private static string? Constraint(Exception error) => error switch
    {
        PostgresException server => server.ConstraintName,
        MySqlException { Number: MySqlDuplicate } => AfterLast(error.Message, '\'') is { } key ? key[(key.LastIndexOf('.') + 1)..] : null,
        MySqlException { Number: not MySqlCheck } => After(error.Message, "CONSTRAINT `", '`'),
        SqlException { Number: SqlServerDuplicateIndex } => After(error.Message, "unique index '", '\''),
        SqlException { Number: not SqlServerDuplicate } => After(error.Message, "constraint \"", '"'),
        MySqlException or SqlException => After(error.Message, "'", '\''),
        SqliteException => After(error.Message, "constraint failed: ", '\''),
        _ => null,
    };

    /// <summary>Finds the column that an error names.</summary>
    /// <param name="error">Error.</param>
    /// <param name="table">Table.</param>
    /// <returns>The column, or null.</returns>
    private static string? Column(Exception error, TableModel table)
    {
        var name = error switch
        {
            PostgresException server => server.ColumnName,
            MySqlException => After(error.Message, "olumn '", '\'') ?? After(error.Message, "Field '", '\'') ?? AfterLast(error.Message, '`'),
            SqliteException => After(error.Message, "constraint failed: ", '\'') is { } path ? path[(path.LastIndexOf('.') + 1)..] : null,
            SqlException => After(error.Message, "olumn '", '\''),
            _ => null,
        };
        return name is not null && table.Column(name) is not null ? name : null;
    }

    /// <summary>Finds the changed column whose text exceeds its declared length.</summary>
    /// <param name="table">Table.</param>
    /// <param name="change">Rejected change, or null.</param>
    /// <returns>The column, or null.</returns>
    private static string? LongColumn(TableModel table, PlannedChange? change)
    {
        foreach (var (column, value) in change?.Values ?? [])
        {
            var limit = DeclaredType.Parse(table.Columns[column].Type).Number(0);
            if (limit != 0 && value is string text && text.Length > limit)
            {
                return table.Columns[column].Name;
            }
        }

        return null;
    }

    /// <summary>Finds the column of a value that the message repeats instead of naming the column.</summary>
    /// <param name="error">Error.</param>
    /// <param name="table">Table.</param>
    /// <param name="change">Rejected change, or null.</param>
    /// <returns>The column, or null when several can be meant.</returns>
    private static string? NamedValue(Exception error, TableModel table, PlannedChange? change)
    {
        var values = change?.Values ?? [];
        var found = values.Length == 1 ? values : Array.FindAll(values, value => value.Value is string text && IsNamed(error, text, table.Columns[value.Column].Type));
        return found is [var single] ? table.Columns[single.Column].Name : null;
    }

    /// <summary>Reports whether a message repeats a value. SQL Server names only the type when it cannot read a shape or a document.</summary>
    /// <param name="error">Error.</param>
    /// <param name="text">Value.</param>
    /// <param name="type">Declared type of the column.</param>
    /// <returns>Whether the message can be about the value.</returns>
    private static bool IsNamed(Exception error, string text, string type) => error switch
    {
        SqlException { Number: SqlServerRoutine } => error.Message.Contains($"\"{type}\"", StringComparison.OrdinalIgnoreCase),
        SqlException { Number: >= SqlServerXml and < SqlServerXmlEnd } => type.StartsWith("xml", StringComparison.OrdinalIgnoreCase),
        SqlException => error.Message.Contains($"'{text}'", StringComparison.Ordinal),
        _ => error.Message.Contains($"\"{text}\"", StringComparison.Ordinal),
    };

    /// <summary>Finds what is wrong with a value of a type that is a .NET class of SQL Server.</summary>
    /// <param name="error">Error.</param>
    /// <returns>The sentence after its number, or null when the message has none.</returns>
    private static string? Detail(Exception error) => error is SqlException { Number: SqlServerRoutine } && After(error.Message, "Exception: ", '\n') is { } detail
        ? detail[(detail.IndexOf(": ", StringComparison.Ordinal) + ": ".Length)..].Trim()
        : null;

    /// <summary>Extracts the text between a marker and a closing character.</summary>
    /// <param name="message">Message.</param>
    /// <param name="marker">Text before the name.</param>
    /// <param name="end">Character after the name.</param>
    /// <returns>The name, or null.</returns>
    private static string? After(string message, string marker, char end)
    {
        var start = message.IndexOf(marker, StringComparison.Ordinal);
        if (start < 0)
        {
            return null;
        }

        start += marker.Length;
        var stop = message.IndexOf(end, start);
        return stop < 0 ? message[start..].TrimEnd('.') : message[start..stop];
    }

    /// <summary>Extracts the last quoted text.</summary>
    /// <param name="message">Message.</param>
    /// <param name="quote">Quote character.</param>
    /// <returns>The text, or null.</returns>
    private static string? AfterLast(string message, char quote)
    {
        var stop = message.LastIndexOf(quote);
        var start = stop <= 0 ? -1 : message.LastIndexOf(quote, stop - 1);
        return start < 0 ? null : message[(start + 1)..stop];
    }
}
