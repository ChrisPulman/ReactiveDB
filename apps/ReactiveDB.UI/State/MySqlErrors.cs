// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.State;

/// <summary>Explains the codes of MySQL and MariaDB.</summary>
internal static class MySqlErrors
{
    /// <summary>End of a quoted name.</summary>
    private const string Quote = "'";

    /// <summary>Text before a column name.</summary>
    private const string Column = "column '";

    /// <summary>Advice for a lost connection.</summary>
    private const string Reconnect = "Try again to reconnect.";

    /// <summary>Gets the advice in the order in which it is tried.</summary>
    internal static ErrorRule[] Rules { get; } =
    [
        new("1146", "Table '", Quote, "There is no table or view named '{name}'.", "Check the name in the explorer. Some servers distinguish capital letters.", NameKind.Object),
        new("1054", "Unknown column '", Quote, "There is no column named '{name}'.", "Text needs quotes. Check the name in the explorer.", NameKind.Object),
        new("1064", "near '' at line", null, "The statement ends too early.", "Look for a missing closing parenthesis, quote or value."),
        new("1064", "near '", "' at line", "The statement cannot be understood at '{name}'.", "Check the spelling and the word before it.", NameKind.Keyword),
        new("1305", " ", " does not exist", "There is no function or procedure named {name}."),
        new("1630", "FUNCTION ", " does not exist", "There is no function named {name}."),
        new("1052", "Column '", Quote, "Several tables have a column named '{name}'.", "Write the table name before it.", NameKind.Place),
        new("1050", "Table '", Quote, "'{name}' already exists.", "Choose another name, or add IF NOT EXISTS."),
        new("1049", "Unknown database '", Quote, "There is no database named '{name}' on this server."),
        new("1042", null, null, "The server cannot be reached.", "Check the address and port, that the server is running and that no firewall blocks it."),
        new("1044", null, null, "Your user is not allowed to use this database."),
        new("1045", null, null, "The user name or password is not correct."),
        new("1046", null, null, "No database is selected.", "Write the database name before the table name."),
        new("1142", null, null, "Your user is not allowed to do this.", "Ask the administrator for the permission."),
        new("1227", null, null, "Your user is not allowed to do this.", "Ask the administrator for the permission."),
        new("1062", "Duplicate entry '", Quote, "Another row already has the value '{name}'.", "Use a different value, or INSERT ... ON DUPLICATE KEY UPDATE."),
        new("1048", "Column '", Quote, "The column '{name}' needs a value.", null, NameKind.Place),
        new("1364", "Field '", Quote, "The column '{name}' needs a value.", "Add it to the INSERT, or give the column a default.", NameKind.Place),
        new("1451", null, null, "Other rows still refer to this row.", "Remove or change them first."),
        new("1452", null, null, "The row refers to a row that does not exist.", "Add the referenced row first."),
        new("1406", Column, Quote, "The value is longer than the column '{name}' allows.", null, NameKind.Place),
        new("1264", Column, Quote, "The number is too large for the column '{name}'.", null, NameKind.Place),
        new("1366", Column, Quote, "The value does not fit the type of the column '{name}'."),
        new("1205", null, null, "Another user is changing the same rows.", "Try again in a moment."),
        new("1213", null, null, "This statement and another one waited for each other, so the server stopped this one.", "Run it again."),
        new("1290", null, null, "The server only allows reading."),
        new("1317", null, null, "The statement was stopped."),
        new("3024", null, null, "The statement took longer than the server allows.", "Limit the rows, or raise max_execution_time."),
        new("1969", null, null, "The statement took longer than the server allows.", "Limit the rows, or raise max_statement_time."),
        new("-1", null, null, "The server did not answer in time.", "Limit the rows, or try again when the server is less busy."),
        new("2006", null, null, "The server closed the connection.", Reconnect),
        new("2013", null, null, "The connection was lost.", Reconnect),
        new(null, "Parameter '", "' must be defined", "The variable {name} has no value.", "Add Allow User Variables=true to the connection to use variables of the server."),
    ];
}
