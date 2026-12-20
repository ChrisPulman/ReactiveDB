// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks SQL named CSV options through the TextReader query API.</summary>
public sealed class CsvNamedOptionTests
{
    /// <summary>Expected physical record count.</summary>
    private const int RowCount = 2;

    /// <summary>Named type declarations.</summary>
    private const string Columns = "columns={'id':'INTEGER','name':'VARCHAR'}";

    /// <summary>Applies declared types, header selection, delimiter aliases, quoting and a null sentinel.</summary>
    /// <param name="function">Reader function alias.</param>
    /// <param name="header">Whether the source contains a header.</param>
    /// <param name="separator">Delimiter option alias.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("read_csv", true, "delim")]
    [Arguments("read_csv_auto", true, "sep")]
    [Arguments("read_csv", false, "sep")]
    [Arguments("read_csv_auto", false, "delim")]
    public async Task DeclaredOptions(string function, bool header, string separator)
    {
        const int secondId = 2;
        var prefix = header ? "id;name\n" : string.Empty;
        using var reader = new StringReader($"{prefix}1;|alpha;beta|\n2;NA\n");
        var sql = $"SELECT * FROM {function}('input', header={header}, {Columns}, {separator}=';', quote='|', nullstr='NA')";
        var rows = await reader.QueryCsvAutoAsync(sql, default).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(RowCount);
        await Assert.That(rows[0]["id"]).IsEqualTo(1);
        await Assert.That(rows[0]["name"]).IsEqualTo("alpha;beta");
        await Assert.That(rows[1]["id"]).IsEqualTo(secondId);
        await Assert.That(rows[1]["name"]).IsNull();
    }

    /// <summary>Explicit headers retain text rows that inference could mistake for column names.</summary>
    /// <param name="function">Reader function alias.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("read_csv")]
    [Arguments("read_csv_auto")]
    public async Task HeaderFalsePreservesFirstRecord(string function)
    {
        using var reader = new StringReader("first,alpha\nsecond,beta\n");
        var sql = $"SELECT * FROM {function}('input', header=false, columns={{'id':'VARCHAR','name':'VARCHAR'}})";
        var rows = await reader.QueryCsvAutoAsync(sql, default).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(RowCount);
        await Assert.That(rows[0]["id"]).IsEqualTo("first");
        await Assert.That(rows[1]["id"]).IsEqualTo("second");
    }

    /// <summary>Rejects missing stream bindings and inconsistent declared widths.</summary>
    /// <param name="source">Invalid source.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("other")]
    [Arguments("read_csv_auto('other')")]
    [Arguments("read_csv('input', header=true, columns={'id':'INTEGER'})")]
    public async Task InvalidBinding(string source)
    {
        using var reader = new StringReader("id,name\n1,alpha\n");
        await Assert.That(async () => await reader.QueryCsvAutoAsync($"SELECT * FROM {source}", default).ToArrayAsync()).Throws<FormatException>();
    }

    /// <summary>Respects explicit quotes across row boundaries and an incomplete final sample.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task CustomQuoteSample()
    {
        const int padding = 70_000;
        using var reader = new StringReader($"|name|;id\n|alpha|;1\n|{new string('x', padding)}\nend|;2\n");
        var rows = await reader.QueryCsvAutoAsync("SELECT * FROM read_csv_auto('input', sep=';', quote='|', header=true)", default).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(RowCount);
        using var malformed = new StringReader($"name;id\na|b;1\n{new string('x', padding)};2\n");
        await Assert.That(async () => await malformed.QueryCsvAutoAsync("SELECT * FROM read_csv_auto('input', sep=';', quote='|', header=true)", default).ToArrayAsync()).Throws<FormatException>();
    }

    /// <summary>Rejects conflicting, duplicate, unknown and malformed named options.</summary>
    /// <param name="options">Invalid reader option list.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("sep=';', delim=';'")]
    [Arguments("header=true, header=false")]
    [Arguments("nullstr='NA', nullstr='NULL'")]
    [Arguments("quote='|', quote='\"'")]
    [Arguments("columns={'id':'INTEGER'}, columns={'id':'VARCHAR'}")]
    [Arguments("header")]
    [Arguments("unknown_option=true")]
    [Arguments("header='perhaps'")]
    [Arguments("header=2")]
    [Arguments("sep=''")]
    [Arguments("delim='::'")]
    [Arguments("quote='long'")]
    [Arguments("nullstr=2")]
    [Arguments("columns='INTEGER'")]
    [Arguments("columns={'id':'UNKNOWN_TYPE'}")]
    [Arguments("columns={'id':}")]
    public async Task InvalidOptions(string options)
    {
        using var reader = new StringReader("id,name\n1,alpha\n");
        await Assert.That(async () => await reader.QueryCsvAutoAsync($"SELECT * FROM read_csv_auto('input', {options})", default).ToArrayAsync()).Throws<FormatException>();
    }
}
