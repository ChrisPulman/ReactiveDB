// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.State;

/// <summary>Explains the messages of SQLite.</summary>
internal static class SqliteErrors
{
    /// <summary>End of the text that the provider puts in quotes.</summary>
    private const string End = "'.";

    /// <summary>Advice for a locked database.</summary>
    private const string Locked = "Finish or roll back the open transaction there, then try again.";

    /// <summary>Gets the advice in the order in which it is tried.</summary>
    internal static ErrorRule[] Rules { get; } =
    [
        new(null, "no such table: ", End, "There is no table or view named '{name}'.", "Check the name in the explorer.", NameKind.Object),
        new(null, "no such column: ", End, "There is no column named '{name}'.", "Text needs single quotes. Check the name in the explorer.", NameKind.Object),
        new(null, "has no column named ", End, "There is no column named '{name}'.", "Check the name in the explorer.", NameKind.Object),
        new(null, "no such function: ", End, "There is no function named '{name}'.", null, NameKind.Place),
        new(null, "ambiguous column name: ", End, "Several tables have a column named '{name}'.", "Write the table name before it.", NameKind.Place),
        new(null, "near \"", "\": syntax error", "The statement cannot be understood at '{name}'.", "Check the spelling and the word before it.", NameKind.Keyword),
        new(null, "incomplete input", null, "The statement ends too early.", "Look for a missing closing parenthesis, quote or value."),
        new(null, "UNIQUE constraint failed: ", End, "Another row already has this value in {name}.", "Use a different value, or INSERT OR REPLACE."),
        new(null, "NOT NULL constraint failed: ", End, "The column {name} needs a value."),
        new(null, "CHECK constraint failed: ", End, "A value breaks this rule of the table: {name}."),
        new(null, "FOREIGN KEY constraint failed", null, "The change breaks a link between tables.", "Add the referenced row first, or remove the rows that refer to it."),
        new(null, "cannot start a transaction within a transaction", null, "A transaction is already open.", "Run COMMIT or ROLLBACK first."),
        new(null, "Cannot add a NOT NULL column with default value NULL", null, "A new column that needs a value also needs a default.", "Add DEFAULT with a value to the column."),
        new(null, "Cannot add a UNIQUE column", null, "SQLite cannot add a column with a unique value.", "Add the column first, then create a unique index on it."),
        new(null, "Cannot add a PRIMARY KEY column", null, "SQLite cannot add a primary key to an existing table.", "Create a new table with the key and copy the rows."),
        new(null, "already exists", null, "An object with this name already exists.", "Choose another name, or add IF NOT EXISTS."),
        new("5", null, null, "Another program is changing this database.", Locked),
        new("6", null, null, "Another statement is using this table.", Locked),
        new("8", null, null, "The database can only be read.", "Check that you may change the file and its folder."),
        new("9", null, null, "The statement was stopped."),
        new("11", null, null, "The database file is damaged.", "Restore a backup."),
        new("13", null, null, "The disk is full.", "Free some space, then try again."),
        new("14", null, null, "The database file cannot be opened.", "Check that the file exists and that you may read it."),
        new("26", null, null, "The file is not a SQLite database, or it is encrypted.", "Check that you selected the right file."),
    ];
}
