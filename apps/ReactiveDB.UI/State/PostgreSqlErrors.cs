// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.State;

/// <summary>Explains the codes of PostgreSQL.</summary>
internal static class PostgreSqlErrors
{
    /// <summary>Quote around names.</summary>
    private const string Quote = "\"";

    /// <summary>End of a message about something missing.</summary>
    private const string Missing = "\" does not exist";

    /// <summary>End of a message about something missing whose name has no quotes.</summary>
    private const string PlainMissing = " does not exist";

    /// <summary>Code of an operator or function that does not exist.</summary>
    private const string Operation = "42883";

    /// <summary>Code of a table or view that does not exist.</summary>
    private const string Relation = "42P01";

    /// <summary>Text before a column name.</summary>
    private const string Column = "column \"";

    /// <summary>Text before a constraint name.</summary>
    private const string Constraint = "constraint \"";

    /// <summary>Advice for values that do not fit.</summary>
    private const string Convert = "Add a conversion, for example value::integer or CAST(value AS integer).";

    /// <summary>Gets the advice in the order in which it is tried.</summary>
    internal static ErrorRule[] Rules { get; } =
    [
        new(Relation, "relation \"", Missing, "There is no table or view named '{name}'.", "Check the name in the explorer. Names with capital letters need double quotes.", NameKind.Object),
        new(
            Relation,
            "missing FROM-clause entry for table \"",
            Quote,
            "The query uses '{name}' but does not name it after FROM.",
            "Add the table with JOIN, or use the short name given in FROM.",
            NameKind.Object),
        new(Relation, Quote, Missing, "There is no table or view named '{name}'.", "Check the name in the explorer. Names with capital letters need double quotes.", NameKind.Object),
        new("3F000", Quote, Missing, "There is no schema named '{name}'.", "Check the name in the explorer.", NameKind.Object),
        new("42704", Quote, Missing, "There is nothing named '{name}'.", "Check the spelling of the type, index or user.", NameKind.Place),
        new("42703", Column, Missing, "There is no column named '{name}'.", "Text needs single quotes. Names with capital letters need double quotes.", NameKind.Object),
        new("42703", "column ", PlainMissing, "There is no column named '{name}'.", "Names with capital letters need double quotes.", NameKind.Object),
        new(Operation, "operator does not exist: ", string.Empty, "The values cannot be combined like this: {name}.", Convert),
        new(Operation, "function ", PlainMissing, "There is no function {name}.", "Check the spelling and the types of the values between the parentheses."),
        new("42601", "syntax error at or near \"", Quote, "The statement cannot be understood at '{name}'.", "Check the spelling and the word before it.", NameKind.Keyword),
        new("42601", "syntax error at end of input", null, "The statement ends too early.", "Look for a missing closing parenthesis or a missing value."),
        new("42P08", null, null, "The type of a parameter cannot be determined.", "Write it next to the parameter, for example $1::date."),
        new("42804", null, null, "The value has another type than the column.", Convert),
        new("42803", Column, Quote, "The column '{name}' must be in GROUP BY or inside a function such as sum.", null, NameKind.Place),
        new("42702", "column reference \"", Quote, "Several tables have a column named '{name}'.", "Write the table name before it.", NameKind.Place),
        new("42P07", "relation \"", Quote, "'{name}' already exists.", "Choose another name, or add IF NOT EXISTS."),
        new("42501", null, null, "Your user is not allowed to do this.", "Ask the administrator for the permission."),
        new("22P02", ": \"", Quote, "The text '{name}' cannot be converted to the needed type.", null, NameKind.Place),
        new("22001", null, null, "The text is longer than the column allows."),
        new("22003", null, null, "A number is too large for its type."),
        new("22012", null, null, "The statement divides by zero.", "Use NULLIF(divisor, 0) to get NULL instead."),
        new("23505", Constraint, Quote, "Another row already has this value ({name}).", "Use a different value, or INSERT ... ON CONFLICT."),
        new("23503", Constraint, Quote, "The change breaks a link between tables ({name}).", "Add the referenced row first, or remove the rows that refer to it."),
        new("23502", Column, Quote, "The column '{name}' needs a value.", "Give a value, or change the column so that it accepts NULL.", NameKind.Place),
        new("23514", Constraint, Quote, "A value breaks the rule {name} of the table."),
        new("25001", null, null, "This command cannot run inside a transaction.", "Run it alone, without other statements."),
        new("25006", null, null, "The connection only allows reading.", "Connect to the main server, or start a transaction that can write."),
        new("25P02", null, null, "An earlier statement of this transaction failed.", "Run ROLLBACK, then start again."),
        new("2BP01", null, null, "Other objects depend on this one.", "Drop them first, or add CASCADE to drop them too."),
        new("28P01", null, null, "The user name or password is not correct."),
        new("28000", null, null, "The server does not accept this user from here."),
        new("3D000", "database \"", Quote, "There is no database named '{name}' on this server."),
        new("40001", null, null, "Another user changed the same rows at the same time.", "Run the statement again."),
        new("40P01", null, null, "This statement and another one waited for each other, so the server stopped this one.", "Run it again."),
        new("53300", null, null, "The server has too many open connections.", "Close other editors or programs, or try again later."),
        new("55P03", null, null, "Another user is changing this table.", "Try again in a moment."),
        new("57014", null, null, "The server stopped the statement, because it was canceled or took too long.", "Limit the rows, or raise statement_timeout."),
        new("57P01", null, null, "The server closed the connection.", "Try again to reconnect."),
    ];
}
