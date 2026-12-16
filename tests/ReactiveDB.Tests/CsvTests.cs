// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;

namespace ReactiveDB.Tests;

/// <summary>Exercises CSV as a streaming table source and sink.</summary>
public sealed class CsvTests
{
    /// <summary>Checks escaped delimiters, quoted line breaks and distinct null and empty values.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task RoundTrip()
    {
        const string record = "id,,\"\",\"a,b\",\"c\"\"d\",\"x\r\ny\"\n";
        using var input = new StringReader(record);
        await using var output = new StringWriter(CultureInfo.InvariantCulture);
        var table = new Table<string, string?[]>(static row => row[0]!);
        _ = await table.InsertFromAsync(Csv.ReadAsync(input, CancellationToken.None), CancellationToken.None);
        await Assert.That(table.Current.Rows["id"][1]).IsNull();
        await Assert.That(await Csv.WriteAsync(table.ReadAsync(), output, CancellationToken.None)).IsEqualTo(1L);
        await Assert.That(output.ToString()).IsEqualTo(record);
    }

    /// <summary>Verifies partial records and split delimiters across buffered reads.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task Boundaries()
    {
        const int block = 4096;
        const int count = 4;
        var field = new string('a', block - 1);
        using var input = new StringReader($"{field}\r\nb\rc\nlast,");
        using var operation = new CancellationTokenSource();
        using var consumer = new CancellationTokenSource();
        var rows = await Csv.ReadAsync(input, operation.Token).ToArrayAsync(consumer.Token);
        await Assert.That(rows.Length).IsEqualTo(count);
        await Assert.That(rows[0][0]).IsEqualTo(field);
        await Assert.That(rows[1][0]).IsEqualTo("b");
        await Assert.That(rows[^1][1]).IsNull();
    }

    /// <summary>Checks final fields without line endings.</summary>
    /// <param name="input">Encoded field.</param>
    /// <param name="expected">Decoded field.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments("\"\"", "")]
    [Arguments("plain", "plain")]
    public async Task FinalField(string input, string expected)
    {
        using var reader = new StringReader(input);
        var record = await Csv.ReadAsync(reader, CancellationToken.None).SingleAsync();
        await Assert.That(record[0]).IsEqualTo(expected);
    }

    /// <summary>Rejects malformed input without publishing a partial insert.</summary>
    /// <param name="bad">Invalid field.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments("a\"b")]
    [Arguments("\"a\"b")]
    [Arguments("\"a")]
    public async Task InvalidInput(string bad)
    {
        using var reader = new StringReader($"ok\n{bad}");
        var table = new Table<string, string?[]>(static row => row[0]!);
        var rows = Csv.ReadAsync(reader, CancellationToken.None);
        await Assert.That(async () => await table.InsertFromAsync(rows, CancellationToken.None)).Throws<FormatException>();
        await Assert.That(table.Current.Rows.IsEmpty).IsTrue();
    }

    /// <summary>Rejects records with no columns.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task NoColumns()
    {
        await using var writer = new StringWriter(CultureInfo.InvariantCulture);
        var table = new Table<int, string?[]>(static _ => 0);
        _ = await table.InsertAsync([Array.Empty<string?>()]);
        await Assert.That(async () => await Csv.WriteAsync(table.ReadAsync(), writer, CancellationToken.None)).Throws<ArgumentException>();
    }
}
