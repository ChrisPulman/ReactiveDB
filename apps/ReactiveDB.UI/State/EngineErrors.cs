// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.State;

/// <summary>Explains messages of the database engine.</summary>
internal static class EngineErrors
{
    /// <summary>End of a quoted name.</summary>
    private const string Quote = "'";

    /// <summary>End of a quoted name and of the sentence.</summary>
    private const string QuoteEnd = "'.";

    /// <summary>Advice for an unknown table or column.</summary>
    private const string Browse = "Check the name in the explorer.";

    /// <summary>Advice for a mistake at the start of a statement.</summary>
    private const string Statements = "Check the first words of the statement. Permissions, VACUUM and other server commands are not part of this database.";

    /// <summary>Advice for a damaged file.</summary>
    private const string Restore = "Restore a backup, or check another copy of the file.";

    /// <summary>Advice for SQL that cannot open files.</summary>
    private const string Files = "Query a file with a plain SELECT on a local path, or import it first.";

    /// <summary>Explanation for a data file that breaks the rules of its format.</summary>
    private const string DamagedFile = "The file is damaged, incomplete or in another format than its name says.";

    /// <summary>Advice for links to other files.</summary>
    private const string LinkHelp = "Open the place that the link leads to. A file with *, ? or [ in its name cannot be read beside a link. Rename such a file.";

    /// <summary>Advice for a damaged data file.</summary>
    private const string Again = "Copy the file again from its source.";

    /// <summary>Text that stops in the middle.</summary>
    private const string CutJson = "The JSON text ends too early.";

    /// <summary>Advice for lake tables with newer features.</summary>
    private const string LakeHelp = "Ask the program that writes the table for a copy in Parquet files.";

    /// <summary>Advice for objects that differ from the first ones.</summary>
    private const string JsonHelp = "In JSON options, choose 'One column for each member, also of late objects'. In SQL, add sample_size = -1 after the path.";

    /// <summary>Explanation of words that cannot be searched.</summary>
    private const string BadSearch = "The words to search for are not complete.";

    /// <summary>Advice for the words of a search.</summary>
    private const string SearchHelp = "Write words with spaces between them, a phrase between two quotation marks, and AND, OR or NOT only between words.";

    /// <summary>Message where a value was expected, up to the word that was found instead.</summary>
    private const string NoValue = "Expected a column or literal, found '";

    /// <summary>Gets the advice in the order in which it is tried.</summary>
    internal static ErrorRule[] Rules { get; } =
    [
        new(null, "The given key '", "' was not present in the dictionary", "There is no table or view named '{name}'.", Browse, NameKind.Object),
        new(null, "Unknown table '", Quote, "There is no table or view named '{name}'.", Browse, NameKind.Object),
        new(null, "Unknown schema '", Quote, "There is no schema named '{name}'.", Browse, NameKind.Object),
        new(null, "Unknown mapped column '", Quote, "There is no column named '{name}'.", Browse, NameKind.Object),
        new(null, "Unknown or repeated UPDATE column '", Quote, "The column '{name}' does not exist, or it is set twice.", Browse, NameKind.Object),
        new(null, "Repeated column '", Quote, "The column '{name}' is listed twice.", "Remove one of them.", NameKind.Place),
        new(null, NoValue + QuoteEnd, null, "A column name or value is missing.", "Look for a comma or operator without a value after it."),
        new(null, NoValue, QuoteEnd, "There is no column named '{name}'.", Browse, NameKind.Object) { Accepts = ErrorNames.IsColumn },
        new(
            null,
            NoValue,
            QuoteEnd,
            "A column name or value is expected instead of '{name}'.",
            "Look for a missing value, comma or quote before it.",
            NameKind.Place),
        new(
            null,
            "Unknown unary function ",
            ".",
            "There is no function named {name} that takes these values.",
            "Check the spelling and the number of values between the parentheses.",
            NameKind.Place),
        new(
            null,
            "Invalid arguments for ST_",
            ".",
            "The spatial function ST_{name} cannot be used like this.",
            "Run LOAD spatial; first. If it is loaded, check the values between the parentheses."),
        new(null, "Invalid arguments for ", ".", "The function {name} does not accept these values.", "Check the number and types of the values between the parentheses.", NameKind.Place),
        new(null, "Unexpected token ''.", null, "The statement ends too early.", "Look for a missing closing parenthesis or quote."),
        new(null, "Unexpected token '", QuoteEnd, "The statement cannot be understood at '{name}'.", "If it is a new name for the column, write AS before it.", NameKind.Keyword),
        new(null, "Expected '', found '", QuoteEnd, "The statement should end before '{name}'.", "Check the spelling, and separate statements with a semicolon.", NameKind.Keyword),
        new(null, "Expected '", "', found ''.", "The statement ends too early: '{name}' is missing."),
        new(null, "Expected '", "', found '", "'{name}' is missing in the statement.", "Check the words around the marked place."),
        new(null, "Expected a wildcard modifier or column pattern", null, "The list of columns cannot be understood after '*'.", "Check that FROM is spelled correctly."),
        new(
            null,
            "Expected an alias distinct from SQL clause keywords",
            null,
            "A condition or name is missing after an SQL word.",
            "Look for a WHERE, GROUP BY or ORDER BY without a continuation."),
        new(
            null,
            "Invalid FROM clause",
            null,
            "The part after FROM cannot be understood.",
            "Check the table name, the spelling of the next word (WHERE, GROUP, ORDER, JOIN) and closing quotes."),
        new(null, "Expected SELECT or VALUES", null, "This command does not return rows here.", Statements),
        new(null, "Expected one table, sequence, view, index or row mutation statement", null, "This statement is not known to the database.", Statements),
        new(null, "Expected SELECT after ", null, "Only a SELECT can be explained or analyzed.", "Write EXPLAIN in front of a query that returns rows."),
        new(null, "Temporary objects can only be created in the temp schema", null, "A temporary table cannot belong to a schema.", "Remove the schema name or the word TEMP."),
        new(
            null,
            "Invalid column declaration '",
            QuoteEnd,
            "The column '{name}' is not declared correctly.",
            "Write a name and a type, for example: price DECIMAL(10, 2) NOT NULL.",
            NameKind.Place),
        new(
            null,
            "Unsupported cast target '",
            QuoteEnd,
            "'{name}' is not a type of this database.",
            "Named CHECK and FOREIGN KEY constraints also end here: write them without CONSTRAINT and a name.",
            NameKind.Place),
        new(null, "Duplicate projection column", null, "Two result columns have the same name.", "Give one of them another name with AS."),
        new(
            null,
            "compatible comparable types",
            null,
            "The compared values have different types, such as text and a number.",
            "Convert one side, for example CAST(code AS INTEGER), or put quotes around the text."),
        new(null, "QUALIFY requires a window projection", null, "QUALIFY needs a window function in the column list.", "Add one with OVER (...), or use WHERE or HAVING."),
        new(null, "FILTER requires a window aggregate", null, "FILTER can only be used with an aggregate such as sum or count."),
        new(
            null,
            "INSERT column count does not match the source",
            null,
            "The number of values differs from the number of columns.",
            "List the columns after the table name and give one value for each."),
        new(
            null,
            "The input string '",
            "' was not in a correct format",
            "The text '{name}' is not a number.",
            "Use a number, or convert the column before calculating with it.",
            NameKind.Place),
        new(null, "Cannot convert value to ", ".", "A value cannot be converted to {name}.", "TRY_CAST returns NULL for such values instead of stopping."),
        new(null, "Invalid value for column '", QuoteEnd, "The value for the column '{name}' has the wrong type or format.", "Check the type of the column in the explorer.", NameKind.Place),
        new(
            null,
            "A mutation requires a single writable catalog",
            null,
            "This change is not possible here: the database is read-only, or the statement writes to one database and reads another.",
            "Copy the rows into the writable database first."),
        new(
            null,
            "Specify a conflict target when multiple",
            null,
            "The table has several unique keys, so the conflicting one must be named.",
            "Write ON CONFLICT (column) with the key that decides."),
        new(null, "Duplicate primary key during recovery", null, "The database file contains the same key twice and cannot be opened.", Restore),
        new(null, "Duplicate primary key", null, "A row with this primary key already exists.", "Use another key, or INSERT OR REPLACE to overwrite the existing row."),
        new(null, "Duplicate value for UNIQUE (", ")", "Another row already has this value in {name}.", "The column only accepts different values."),
        new(null, "Column '", "' cannot be null", "The column '{name}' needs a value.", "Give a value, or change the column so that it accepts NULL.", NameKind.Place),
        new(null, "Row violates a CHECK constraint", null, "A value breaks a rule of the table.", "The rule is a CHECK in the definition of the table."),
        new(null, "still references '", Quote, "Other rows or tables still refer to '{name}'.", "Remove or change the rows that refer to it first."),
        new(null, "Table already exists", null, "A table with this name already exists.", "Choose another name, or write CREATE TABLE IF NOT EXISTS."),
        new(null, "A view is read-only", null, "Rows of a view cannot be changed.", "Change the table that the view reads."),
        new(null, "The database has advanced since this transaction started", null, "The database was changed at the same time, so nothing was saved.", "Run the statement again."),
        new(null, "Cannot allocate a buffer of size", null, "This database has reached the 2 GB file limit.", "Move data into another database or delete rows."),
        new(null, "Incomplete or oversized ReactiveDB", null, "The file is incomplete, is not a ReactiveDB database or is larger than 2 GB.", Restore),
        new(null, "Incomplete or corrupt ReactiveDB", null, "The database file is damaged.", Restore),
        new(
            null,
            "Missing checkpoint or intermediate journal segment",
            null,
            "A file that belongs to the database is missing.",
            "Copy the database together with the files that start with the same name."),
        new(
            null,
            "could not confirm it reached stable storage",
            null,
            "The computer did not confirm that the last change was written to disk.",
            "Close the database, open it again and check the latest change."),
        new(null, "The restoration destination or its journal already exists", null, "The target file already exists.", "Choose a new file name. A restore never overwrites a database."),
        new(null, "The export directory already exists", null, "The target folder already exists.", "Choose a new folder."),
        new(null, "The COPY destination already exists", null, "The target file already exists.", "Choose another name, or add OVERWRITE true."),
        new(
            null,
            "Register table '",
            QuoteEnd,
            "The table '{name}' was created by a .NET program that defines its columns in code.",
            "Open the database with that program, or name the key field of the table."),
        new(null, "Register WithRowFactory", null, "The rows of this table can only be changed by the .NET program that created it."),
        new(null, "Table must be registered", null, "This table was created by a .NET program that defines its columns in code."),
        new(null, "XLSX package exceeds limits", null, "The Excel file is too large or damaged.", "Save it again, or export it as CSV and import that."),
        new(null, "CSV width differs", null, "A line has more or fewer fields than the first one.", "In Text options, the setting 'Lines that do not fit the columns' decides what happens to them."),
        new(null, "cannot pass through links", null, "Queries do not follow links to other files or folders.", LinkHelp),
        new(null, "The export manifest is ", null, "The file manifest.json of the folder is damaged or was changed, so nothing was imported.", "Export the database again."),
        new(null, "Unterminated CSV quote", null, "A text in quotes does not end.", "In Text options, choose another Quote, or leave out the lines that do not fit the columns."),
        new(null, "Truncated Parquet file", null, DamagedFile, Again),
        new(null, "Truncated compact input", null, DamagedFile, Again),
        new(null, "Truncated gzip", null, DamagedFile, Again),
        new(null, "Found truncated data while decoding", null, "The compressed file ends too early.", Again),
        new(null, "input:$.", ": unexpected field outside the sampled schema", "A late object has the member '{name}', which the first objects of the file do not have.", JsonHelp, NameKind.Place),
        new(null, "input:$.", ": expected ", "The values of the member '{name}' have another type than in the first objects of the file.", JsonHelp, NameKind.Place),
        new(null, "Invalid Parquet", null, DamagedFile, Again),
        new(null, "Invalid ORC", null, DamagedFile, Again),
        new(null, "Invalid Avro object container magic", null, DamagedFile, Again),
        new(null, "Expected an Arrow IPC", null, DamagedFile, Again),
        new(null, "Central Directory", null, DamagedFile, Again),
        new(null, "archive entry was compressed using an unsupported compression method", null, DamagedFile, Again),
        new(null, "Expected object at ", null, "The JSON text holds values instead of records.", "Rows are made of objects such as {\"name\": \"Ann\"}, one after another or in a list."),
        new(null, "Expected depth to be zero at the end of the JSON payload", null, CutJson, Again),
        new(null, "but instead reached end of data", null, CutJson, Again),
        new(null, Quote, "' is an invalid end of a number", CutJson, Again) { Accepts = ErrorNames.IsCutJson },
        new(null, Quote, "' is an invalid JSON literal", CutJson, Again) { Accepts = ErrorNames.IsCutJson },
        new(null, "BytePositionInLine", null, "This is not valid JSON.", "The message tells the line and the position of the mistake. Both numbers start at 0."),
        new(null, "Delta table feature configuration is unsupported", null, "This Delta Lake table uses settings that are not supported.", LakeHelp),
        new(null, "Delta deletion vectors are unsupported", null, "This Delta Lake table marks deleted rows in separate files, which is not supported.", LakeHelp),
        new(null, "Unsupported Delta action", null, "This Delta Lake table uses a feature that is not supported.", LakeHelp),
        new(null, "No full-text index exists", null, "The table has no full-text index.", "Create one before searching with match_bm25."),
        new(
            null,
            "Drop the full-text index before changing a referenced column",
            null,
            "The word search index of the table uses this column.",
            "Delete the index with 'Word search index…' in the menu of the table, make the change, and create the index again."),
        new(null, "Expected a search literal", null, BadSearch, SearchHelp),
        new(null, "Unexpected search token", null, BadSearch, SearchHelp),
        new(null, "Missing closing search parenthesis", null, BadSearch, "Add the missing parenthesis, or leave out the other one."),
        new(null, "Unterminated or empty search phrase", null, BadSearch, SearchHelp),
        new(
            null,
            "Expected distinct indexed full-text columns",
            null,
            "The word search index of the table does not have one of these columns.",
            "Name only indexed columns, each once, or create the index again with 'Word search index…' in the menu of the table."),
        new(
            null,
            "Every stopword row must contain one non-null word",
            null,
            "The table with the ignored words has a row without a word or with several words.",
            "Write one word into each row, without spaces and other signs, or enter the words in the dialog."),
        new(null, "InterchangeUnsupported: remote paths", null, "Files on the internet cannot be read by SQL.", "Download the file with \"Open from the web\", and use its local path."),
        new(null, "Remote object unavailable", null, "The file on the server is not available, has changed or is too large.", "Check the address, then try again."),
        new(null, "Expected a trusted HTTPS", null, "This address cannot be used.", "Enter an address that starts with https and has no user name."),
        new(null, "InterchangeUnsupported: glob", null, "One local file must be named here.", Files),
        new(null, "InterchangeUnsupported: ", null, "Files cannot be opened by this kind of statement.", Files),
        new(null, "Recursive query exceeded", null, "The recursive query produced too many rows.", "Check the condition that ends the recursion."),
        new(null, "Link operation denied", null, "The server does not allow this operation.", "Ask its owner to allow it for your certificate."),
        new(
            null,
            "Unable to read beyond the end of the stream",
            null,
            "The data ended too early.",
            "A server ends a link this way when a statement has an error, returns more than 1,024 rows or uses an unsupported type. A file is incomplete."),
        new(
            null,
            "Microsoft.SqlServer.Types",
            null,
            "The result has a geography, geometry or hierarchyid column, which cannot be read directly.",
            "Convert it in the query, for example with column.ToString()."),
        new(null, "Exception while ", null, "The connection to the server was lost.", "Check the network and the server, then try again."),
        new(null, "because it is being used by another process", null, "This file is already open here or in another program.", "Close it first, then try again."),
    ];
}
