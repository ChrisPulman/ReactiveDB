// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Net.Sockets;
using System.Security.Authentication;
using Microsoft.Data.Sqlite;
using Npgsql;
using ReactiveDB.UI.Data.Links;
using ReactiveDB.UI.State;

namespace ReactiveDB.UI.Tests.State;

/// <summary>Checks messages for failures whose original text does not help the user.</summary>
public sealed class ErrorTextTests
{
    /// <summary>Severity of server messages.</summary>
    private const string Severity = "ERROR";

    /// <summary>Script with a misspelled table on its second line.</summary>
    private const string WrongTable = "SELECT 1;\nSELECT price FROM custmers";

    /// <summary>Script with a misspelled column behind a text value that contains the same word.</summary>
    private const string WrongColumn = "SELECT 'prise' AS label, prise FROM items";

    /// <summary>Tables and columns of the source.</summary>
    private static readonly string[] Names = ["customers", "items", "price", "id"];

    /// <summary>Missing column used to verify that a string value does not receive the error marker.</summary>
    private static readonly ArgumentException MissingColumn = new("Unknown mapped column 'prise'.");

    /// <summary>Failures with their script, the start of the message, a part of the advice and the marked text.</summary>
    private static readonly (Exception Error, string Sql, string Message, string Hint, string Marked)[] Failures =
    [
        (new KeyNotFoundException("The given key 'custmers' was not present in the dictionary."), WrongTable, "There is no table or view named 'custmers'.", "Did you mean customers?", "custmers"),
        (new KeyNotFoundException("Unknown table 'custmers'."), WrongTable, "There is no table or view named 'custmers'.", "Did you mean customers?", "custmers"),
        (MissingColumn, WrongColumn, "There is no column named 'prise'.", "Did you mean price?", "prise"),
        (new ArgumentException("Expected a column or literal, found 'FROM'."), "SELECT a, FROM t", "A column name or value is expected instead of 'FROM'.", "missing value", "FROM"),
        (new ArgumentException("Expected a column or literal, found 'i.prise'."), "SELECT id FROM items i WHERE i.prise > 1", "There is no column named 'i.prise'.", "Did you mean price?", "i.prise"),
        (new ArgumentException("Unexpected token 'total'."), "SELECT 1 total", "The statement cannot be understood at 'total'.", "AS", "total"),
        (new ArgumentException("Unexpected token 'FORM'."), "SELECT 1 FORM t", "The statement cannot be understood at 'FORM'.", "Did you mean FROM?", "FORM"),
        (new InvalidOperationException("Cannot allocate a buffer of size 4294967296."), "INSERT", "This database has reached the 2 GB file limit.", "Move data", string.Empty),
        (
            new InvalidDataException("Incomplete or oversized ReactiveDB checkpoint or journal segment."),
            "SELECT",
            "The file is incomplete, is not a ReactiveDB database",
            "Restore a backup",
            string.Empty),
        (new NotSupportedException("A mutation requires a single writable catalog."), "INSERT", "This change is not possible here", "Copy the rows", string.Empty),
        (new FormatException("Truncated Parquet file."), "SELECT", "The file is damaged, incomplete or in another format", "Copy the file again", string.Empty),
        (new InvalidDataException("Invalid Avro object container magic."), "SELECT", "The file is damaged, incomplete or in another format", "Copy the file again", string.Empty),
        (new System.Text.Json.JsonException("Expected object at input:$."), "SELECT", "The JSON text holds values instead of records.", "objects", string.Empty),
        (
            new System.Text.Json.JsonException("Expected end of string, but instead reached end of data. LineNumber: 7 | BytePositionInLine: 12."),
            "SELECT",
            "The JSON text ends too early.",
            "Copy the file again",
            string.Empty),
        (new FormatException("Unterminated CSV quote at CSV record 2, field 2."), "SELECT", "A text in quotes does not end.", "In Text options", string.Empty),
        (new UnauthorizedAccessException("Transfer paths cannot pass through links."), "SELECT", "Queries do not follow links", "Open the place", string.Empty),
        (new ArgumentException("Values do not have compatible comparable types."), "SELECT", "The compared values have different types", "CAST", string.Empty),
        (new FormatException("Unterminated or empty search phrase."), "SELECT", "The words to search for are not complete.", "quotation marks", string.Empty),
        (new FormatException("Missing closing search parenthesis."), "SELECT", "The words to search for are not complete.", "parenthesis", string.Empty),
        (new FormatException("Expected distinct indexed full-text columns."), "SELECT", "The word search index of the table does not have one of these columns.", "Word search index", string.Empty),
        (new FormatException("Every stopword row must contain one non-null word."), "PRAGMA", "The table with the ignored words has a row without a word", "one word", string.Empty),
        (new PostgresException("relation \"custmers\" does not exist", Severity, Severity, "42P01", position: 29), WrongTable, "There is no table or view named 'custmers'.", "customers", "custmers"),
        (
            new PostgresException("column \"prise\" does not exist", Severity, Severity, "42703", hint: "Perhaps you meant \"price\".", position: 26),
            WrongColumn,
            "There is no column named 'prise'.",
            "price",
            "prise"),
        (new PostgresException("table \"items2\" does not exist", Severity, Severity, "42P01"), "DROP TABLE items2", "There is no table or view named 'items2'.", "items", "items2"),
        (
            new PostgresException("operator does not exist: integer = text", Severity, Severity, "42883", hint: "Server hint."),
            "SELECT",
            "The values cannot be combined like this: integer = text.",
            "CAST",
            string.Empty),
        (new PostgresException("invalid input syntax: \"a\"", Severity, Severity, "22P02", position: 8), "SELECT 'a'::int", "The text 'a' cannot be converted", string.Empty, "'a'"),
        (new PostgresException("division by zero", Severity, Severity, "22012"), "SELECT 1/0", "The statement divides by zero.", "NULLIF", string.Empty),
        (new SqliteException("SQLite Error 1: 'no such table: custmers'.", 1), WrongTable, "There is no table or view named 'custmers'.", "customers", "custmers"),
        (new SqliteException("SQLite Error 1: 'near \"FORM\": syntax error'.", 1), "SELECT 1 FORM t", "The statement cannot be understood at 'FORM'.", "FROM", "FORM"),
    ];

    /// <summary>Failures that need no advice.</summary>
    private static readonly (Exception Error, string Text)[] Plain =
    [
        (new OperationCanceledException(), "Canceled."),
        (new ArgumentException("The name is empty.", "table"), "The name is empty."),
        (new AggregateException(new TimeoutException()), "The source did not answer in time. Limit the rows, or try again when it is less busy."),
        (new FileNotFoundException("missing.csv"), "missing.csv"),
        (new AuthenticationException("Shop refused the client certificate. Ask the owner."), "Shop refused the client certificate. Ask the owner."),
        (
            new IOException("Closed", new AuthenticationException("Untrusted")),
            "The secure connection was refused. Check that the certificate is valid and names this server. For a private certificate, choose the file of its certificate authority."),
        (new UncertainCommandException("The command may have been executed.", new SocketException()), "The command may have been executed."),
        (new UncertainCommandException("The command may have been executed.", new OperationCanceledException()), "The command may have been executed."),
        (new InvalidOperationException("Exception while writing to stream"), "The connection to the server was lost. Check the network and the server, then try again."),
        (new ObjectDisposedException("pages"), "This result was closed or replaced by a newer one. Run the query again."),
        (
            new NpgsqlException("Exception while writing to stream", new IOException("Unable to write data.", new SocketException())),
            "The connection was lost. Check that the server is running, then try again."),
    ];

    /// <summary>SQL Server CLR columns explain how to convert them.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public async Task ExplainsClrColumns() =>
        await Assert.That(ErrorText.For(new FileNotFoundException("Cannot load assembly 'Microsoft.SqlServer.Types, Version=10.0.0.0'."))).Contains("ToString()");

    /// <summary>A JSON text that ends too early is named as such wherever it was cut, and a wrong value is not.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ExplainsCutJson()
    {
        const string complete = """{"id":2500,"part":-1.5e+10,"name":"a\u00e9\n","yes":true,"no":false,"none":null,"list":[1,{"a":2}]}""";
        for (var length = 1; length < complete.Length; length++)
        {
            await Assert.That(JsonFailure(complete[..length])).IsEqualTo("The JSON text ends too early. Copy the file again from its source.").Because(complete[..length]);
        }

        foreach (var wrong in (string[])["""{"id":25x}""", """{"yes":trye}""", """{"id" 1}"""])
        {
            await Assert.That(JsonFailure(wrong)).StartsWith("This is not valid JSON.").Because(wrong);
        }
    }

    /// <summary>Messages of every source become advice that names the nearest table or column and marks the mistake, and keep the original text.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ExplainsFailuresOfEachSource()
    {
        foreach (var (error, sql, message, hint, marked) in Failures)
        {
            var details = ErrorText.Describe(error, sql, Names);
            await Assert.That(details.Message).StartsWith(message);
            await Assert.That(details.Hint ?? string.Empty).Contains(hint);
            await Assert.That(details.Original).IsEqualTo(error.Message);
            await Assert.That(details.Position < 0 ? string.Empty : sql.Substring(details.Position, details.Length)).IsEqualTo(marked);
        }

        // The word also appears earlier inside a text value, which is not the mistake.
        await Assert.That(ErrorText.Describe(MissingColumn, WrongColumn).Position).IsEqualTo(WrongColumn.LastIndexOf("prise", StringComparison.Ordinal));
        await Assert.That(ErrorText.Describe(MissingColumn, WrongColumn).CanSuggest).IsTrue();
        await Assert.That(ErrorText.Describe(MissingColumn, WrongColumn, Names).CanSuggest).IsFalse();
    }

    /// <summary>Known and unknown failures lose only the parts that concern programmers.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task KeepsClearMessages()
    {
        foreach (var (error, text) in Plain)
        {
            await Assert.That(ErrorText.For(error)).IsEqualTo(text);
        }

        await Assert.That(ErrorText.Original(new InvalidOperationException("Outer", new IOException("Inner")))).IsEqualTo($"Outer{Environment.NewLine}Inner");
    }

    /// <summary>Suggestions accept small mistakes and refuse names that only look similar.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task FindsNearestName()
    {
        await Assert.That(NearestName.Find("custoemrs", Names)).IsEqualTo("customers");
        await Assert.That(NearestName.Find("ITEM", Names)).IsEqualTo("items");
        await Assert.That(NearestName.Find("warehouse", Names)).IsNull();
        await Assert.That(NearestName.Find("xy", Names)).IsNull();
    }

    /// <summary>Reads a JSON text that is not valid.</summary>
    /// <param name="text">Text.</param>
    /// <returns>The explanation, or an empty string when the text is valid.</returns>
    private static string JsonFailure(string text)
    {
        try
        {
            using var document = System.Text.Json.JsonDocument.Parse(text);
            return string.Empty;
        }
        catch (System.Text.Json.JsonException error)
        {
            return ErrorText.For(error);
        }
    }
}
