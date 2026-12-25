// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.State;

/// <summary>Explains the codes of SQL Server.</summary>
internal static class SqlServerErrors
{
    /// <summary>End of a quoted name.</summary>
    private const string Quote = "'";

    /// <summary>Advice for values that already exist.</summary>
    private const string Different = "Use a different value.";

    /// <summary>Gets the advice in the order in which it is tried.</summary>
    internal static ErrorRule[] Rules { get; } =
    [
        new("208", Quote, Quote, "There is no table or view named '{name}'.", "Check the name in the explorer. Tables outside dbo need their schema.", NameKind.Object),
        new("207", Quote, Quote, "There is no column named '{name}'.", "Text needs single quotes. Check the name in the explorer.", NameKind.Object),
        new("102", Quote, Quote, "The statement cannot be understood at '{name}'.", "Check the spelling and the word before it.", NameKind.Keyword),
        new("156", Quote, Quote, "The word '{name}' is not expected here.", "Check the word before it, or write names like this in square brackets.", NameKind.Place),
        new("195", Quote, Quote, "There is no function named '{name}'.", "Your own functions need their schema, for example dbo.name().", NameKind.Place),
        new("209", Quote, Quote, "Several tables have a column named '{name}'.", "Write the table name before it.", NameKind.Place),
        new("8120", Quote, Quote, "The column '{name}' must be in GROUP BY or inside a function such as SUM.", null, NameKind.Place),
        new("229", null, null, "Your user is not allowed to do this.", "Ask the administrator for the permission."),
        new("230", null, null, "Your user is not allowed to read or change this column.", "Ask the administrator for the permission."),
        new("245", null, null, "A text cannot be converted to a number.", "TRY_CONVERT returns NULL for such values instead of stopping."),
        new("8114", null, null, "A value cannot be converted to the needed type.", "TRY_CONVERT returns NULL for such values instead of stopping."),
        new("515", Quote, Quote, "The column '{name}' needs a value.", null, NameKind.Place),
        new("547", null, null, "The change breaks a rule or a link between tables.", "Add the referenced row first, or remove the rows that refer to it."),
        new("2601", null, null, "Another row already has this value.", Different),
        new("2627", null, null, "Another row already has this value.", Different),
        new("2628", null, null, "The text is longer than the column allows."),
        new("8152", null, null, "The text is longer than the column allows."),
        new("2714", Quote, Quote, "'{name}' already exists.", "Choose another name."),
        new("8134", null, null, "The statement divides by zero.", "Use NULLIF(divisor, 0) to get NULL instead."),
        new("1205", null, null, "This statement and another one waited for each other, so the server stopped this one.", "Run it again."),
        new("1222", null, null, "Another user is changing the same rows.", "Try again in a moment."),
        new("3906", null, null, "The database only allows reading."),
        new("4060", null, null, "The database does not exist, or your user cannot open it."),
        new("18456", null, null, "The user name or password is not correct."),
        new("-2", null, null, "The server did not answer in time.", "Limit the rows, or try again when the server is less busy."),
    ];
}
