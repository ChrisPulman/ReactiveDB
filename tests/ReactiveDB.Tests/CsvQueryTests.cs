// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;

namespace ReactiveDB.Tests;

/// <summary>Verifies reader-bound CSV queries.</summary>
public sealed class CsvQueryTests
{
    /// <summary>Applies filtering and aggregation after explicit conversion.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task QueriesReader()
    {
        using var reader = new StringReader("id,name\n1,\"a,b\"\n2,\n3,\"\"\n");
        var schema = new Dictionary<string, Func<string, object?>> { ["id"] = static value => long.Parse(value, CultureInfo.InvariantCulture), ["name"] = static value => value };
        var rows = await reader.QueryCsvAsync("SELECT name, id FROM read_csv('input') WHERE id > 1 ORDER BY id", CsvOptions.Default, schema, CancellationToken.None).ToArrayAsync();
        const int expectedRows = 2;
        await Assert.That(rows.Length).IsEqualTo(expectedRows);
        await Assert.That(rows[0]["name"]).IsNull();
        await Assert.That(rows[1]["name"]).IsEqualTo(string.Empty);
        await Assert.That(reader.Peek()).IsEqualTo(-1);
    }

    /// <summary>Rejects missing bindings and arbitrary paths.</summary>
    /// <param name="sql">Invalid query.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SELECT * FROM other")]
    [Arguments("SELECT * FROM read_csv('elsewhere')")]
    [Arguments("SELECT * FROM read_csv(")]
    [Arguments("SELECT 'FROM read_csv(''input'')' FROM other")]
    [Arguments("SELECT \"FROM read_csv('input')\" FROM other")]
    [Arguments("SELECT 'unterminated")]
    [Arguments("SELECT 'closed'")]
    [Arguments("SELECT \"a\"\"b\" FROM other")]
    public async Task RejectsBinding(string sql)
    {
        using var reader = new StringReader("id\n1\n");
        await Assert.That(() => reader.QueryCsvAsync(sql, CsvOptions.Default, new Dictionary<string, Func<string, object?>>(), CancellationToken.None)).Throws<FormatException>();
    }

    /// <summary>Preserves quoted literals while binding a real source.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task QuotedTokens()
    {
        using var reader = new StringReader("id\n1\n");
        var schema = new Dictionary<string, Func<string, object?>> { ["id"] = static value => value };
        var rows = await reader.QueryCsvAsync("SELECT 'a''b' AS text, id FROM read_csv ( 'input' )", CsvOptions.Default, schema, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows[0]["text"]).IsEqualTo("a'b");
    }

    /// <summary>Reports missing declared columns during streaming.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task MissingColumn()
    {
        using var reader = new StringReader("other\n1\n");
        var schema = new Dictionary<string, Func<string, object?>> { ["id"] = static value => value };
        await Assert.That(async () => await reader.QueryCsvAsync("SELECT id FROM read_csv('input')", CsvOptions.Default, schema, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
    }

    /// <summary>Aggregates converted numeric fields.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Aggregates()
    {
        using var reader = new StringReader("id\n1\n2\n");
        var schema = new Dictionary<string, Func<string, object?>> { ["id"] = static value => long.Parse(value, CultureInfo.InvariantCulture) };
        var rows = await reader.QueryCsvAsync("SELECT SUM(id) AS total FROM read_csv('input')", CsvOptions.Default, schema, CancellationToken.None).ToArrayAsync();
        const long expectedTotal = 3;
        await Assert.That(Convert.ToInt64(rows[0]["total"], CultureInfo.InvariantCulture)).IsEqualTo(expectedTotal);
    }

    /// <summary>Validates public arguments before enumeration.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Guards()
    {
        using var reader = new StringReader(string.Empty);
        const string sql = "SELECT * FROM read_csv('input')";
        var schema = new Dictionary<string, Func<string, object?>>();
        await Assert.That(() => CsvQueryExtensions.QueryCsvAsync(null!, sql, CsvOptions.Default, schema, CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(() => reader.QueryCsvAsync(null!, CsvOptions.Default, schema, CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(() => reader.QueryCsvAsync(sql, null!, schema, CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(() => reader.QueryCsvAsync(sql, CsvOptions.Default, null!, CancellationToken.None)).Throws<ArgumentNullException>();
        var invalidName = new Dictionary<string, Func<string, object?>> { [" "] = static value => value };
        var invalidConverter = new Dictionary<string, Func<string, object?>> { ["id"] = null! };
        await Assert.That(() => reader.QueryCsvAsync(sql, CsvOptions.Default, invalidName, CancellationToken.None)).Throws<ArgumentException>();
        await Assert.That(() => reader.QueryCsvAsync(sql, CsvOptions.Default, invalidConverter, CancellationToken.None)).Throws<ArgumentNullException>();
    }

    /// <summary>Stops streaming when a query limit is reached.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task EarlyLimit()
    {
        using var reader = new StringReader("id\n1\n2\n");
        using var operation = new CancellationTokenSource();
        using var consumer = new CancellationTokenSource();
        var schema = new Dictionary<string, Func<string, object?>> { ["id"] = static value => value };
        var rows = await reader.QueryCsvAsync("SELECT id FROM read_csv('input') LIMIT 1", CsvOptions.Default, schema, operation.Token).ToArrayAsync(consumer.Token);
        await Assert.That(rows.Length).IsEqualTo(1);
    }
}
