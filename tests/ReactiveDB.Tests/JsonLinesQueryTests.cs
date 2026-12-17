// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>JSON stream query checks.</summary>
public sealed class JsonLinesQueryTests
{
    /// <summary>Simple stream selection.</summary>
    private const string Query = "SELECT value FROM read_ndjson('input')";

    /// <summary>Maximum record bytes.</summary>
    private const int RecordLimit = 100;

    /// <summary>Explicit integer projection.</summary>
    private static readonly IReadOnlyDictionary<string, Func<int, object?>> Columns = new Dictionary<string, Func<int, object?>> { ["value"] = static value => value };

    /// <summary>Filters, aliases and aggregates streamed records.</summary>
    /// <param name="sql">Query.</param>
    /// <param name="expected">Expected result.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("SELECT value AS result FROM read_ndjson('input') WHERE value > 1", 2)]
    [Arguments("SELECT SUM(value) AS result FROM read_ndjson('input')", 3)]
    public async Task Queries(string sql, int expected)
    {
        await using var stream = new MemoryStream("1\n2"u8.ToArray());
        var rows = await stream.QueryJsonLinesAsync(
            JsonLinesTestContext.Default.Int32,
            Columns,
            RecordLimit,
            sql,
            CancellationToken.None).ToArrayAsync();
        await Assert.That(Convert.ToInt32(rows[0]["result"])).IsEqualTo(expected);
        await Assert.That(stream.CanRead).IsTrue();
    }

    /// <summary>Preserves quoted text and empty streams.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Empty()
    {
        await using var stream = new MemoryStream();
        var rows = await stream.QueryJsonLinesAsync(
            JsonLinesTestContext.Default.Int32,
            Columns,
            RecordLimit,
            Query,
            CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(0);
    }

    /// <summary>Preserves SQL literals while binding the source.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Quoted()
    {
        await using var stream = new MemoryStream("1"u8.ToArray());
        var rows = await stream.QueryJsonLinesAsync(
            JsonLinesTestContext.Default.Int32,
            Columns,
            RecordLimit,
            "SELECT 'read_ndjson(''input'')' AS result FROM read_ndjson('input')",
            CancellationToken.None).ToArrayAsync();
        await Assert.That(rows[0]["result"]).IsEqualTo("read_ndjson('input')");
    }

    /// <summary>Propagates invalid input and cancellation.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Invalid()
    {
        await using var stream = new MemoryStream("bad"u8.ToArray());
        await Assert.That(() => stream.QueryJsonLinesAsync(
            JsonLinesTestContext.Default.Int32,
            Columns,
            RecordLimit,
            null!,
            CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(() => stream.QueryJsonLinesAsync(
            JsonLinesTestContext.Default.Int32,
            null!,
            RecordLimit,
            "SELECT value FROM input",
            CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(async () => await stream.QueryJsonLinesAsync(
            JsonLinesTestContext.Default.Int32,
            Columns,
            RecordLimit,
            Query,
            CancellationToken.None).ToArrayAsync())
            .Throws<System.Text.Json.JsonException>();
        await Assert.That(async () => await stream.QueryJsonLinesAsync(
            JsonLinesTestContext.Default.Int32,
            Columns,
            RecordLimit,
            Query,
            new(true)).ToArrayAsync())
            .Throws<OperationCanceledException>();
    }

    /// <summary>Passes JSON null records to explicit accessors.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task NullRecord()
    {
        await using var stream = new MemoryStream("null"u8.ToArray());
        IReadOnlyDictionary<string, Func<string?, object?>> columns = new Dictionary<string, Func<string?, object?>> { ["value"] = static value => value };
        var rows = await stream.QueryJsonLinesAsync(
            JsonLinesQueryTestContext.Default.String,
            columns,
            RecordLimit,
            Query,
            CancellationToken.None).ToArrayAsync();
        await Assert.That(rows[0]["value"]).IsNull();
    }
}
