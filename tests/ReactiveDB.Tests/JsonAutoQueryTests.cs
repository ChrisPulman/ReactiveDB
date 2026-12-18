// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks bounded JSON schema discovery.</summary>
public sealed class JsonAutoQueryTests
{
    /// <summary>JSON reader query.</summary>
    private const string AutoSql = "SELECT * FROM read_json('input')";

    /// <summary>Exact fractional sample.</summary>
    private const decimal Fraction = 1.5M;

    /// <summary>Sample prefix length.</summary>
    private const int SampleSize = 2;

    /// <summary>Expected row count.</summary>
    private const int RowCount = 3;

    /// <summary>Last row index.</summary>
    private const int LastRow = 2;

    /// <summary>Record byte bound.</summary>
    private const int Limit = 1024;

    /// <summary>Sampled rows replay exactly once and absent fields become null.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task ReplaysRows()
    {
        await using var stream = new MemoryStream("[{\"a\":1},{\"b\":true},{\"a\":3,\"extra\":4}]"u8.ToArray());
        var rows = await stream.QueryJsonAutoAsync(SampleSize, Limit, "SELECT * FROM read_json_auto('input')", CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(RowCount);
        await Assert.That(rows[0]["a"]).IsEqualTo(1L);
        await Assert.That(rows[0]["b"]).IsNull();
        await Assert.That(rows[1]["b"]).IsTrue();
        await Assert.That(rows[LastRow].ContainsKey("extra")).IsFalse();
        await Assert.That(stream.CanRead).IsTrue();
    }

    /// <summary>Reader aliases project typed values.</summary>
    /// <param name="reader">Source name.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("read_json")]
    [Arguments("read_json_auto")]
    [Arguments("read_ndjson_auto")]
    public async Task TypedValues(string reader)
    {
        await using var stream = new MemoryStream("{\"n\":null,\"s\":\"x\",\"t\":true,\"f\":false,\"d\":1.5,\"large\":1e100,\"a\":[1],\"o\":{}}"u8.ToArray());
        var rows = await stream.QueryJsonAutoAsync(SampleSize, Limit, $"SELECT * FROM {reader}('input')", CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(rows[0]["n"]).IsNull();
    }

    /// <summary>Rejects invalid configuration, invalid records and cancellation.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Guards()
    {
        const string sql = AutoSql;
        await using var stream = new MemoryStream("null"u8.ToArray());
        await Assert.That(static () => ((Stream)null!).QueryJsonAutoAsync(1, Limit, sql, CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(() => stream.QueryJsonAutoAsync(1, Limit, null!, CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(() => stream.QueryJsonAutoAsync(0, Limit, sql, CancellationToken.None)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => stream.QueryJsonAutoAsync(1, 0, sql, CancellationToken.None)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => stream.QueryJsonAutoAsync(1, Limit, "SELECT 'read_json' FROM input", CancellationToken.None)).Throws<FormatException>();
        await Assert.That(async () => await stream.QueryJsonAutoAsync(1, Limit, sql, CancellationToken.None).ToArrayAsync()).Throws<System.Text.Json.JsonException>();
        stream.Position = 0;
        await Assert.That(async () => await stream.QueryJsonAutoAsync(1, Limit, sql, new(true)).ToArrayAsync()).Throws<OperationCanceledException>();
    }

    /// <summary>Empty sources bind an empty relational result.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Empty()
    {
        await using var stream = new MemoryStream("[]"u8.ToArray());
        var rows = await stream.QueryJsonAutoAsync(1, Limit, AutoSql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(0);
    }

    /// <summary>Combines caller and enumeration cancellation tokens.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task EnumerationTokens()
    {
        await using var stream = new MemoryStream("[{\"v\":1}]"u8.ToArray());
        using var first = new CancellationTokenSource();
        using var second = new CancellationTokenSource();
        var rows = await stream.QueryJsonAutoAsync(1, Limit, AutoSql, first.Token).ToArrayAsync(second.Token);
        await Assert.That(rows.Length).IsEqualTo(1);
    }

    /// <summary>Numeric widening is frozen for replay and subsequent rows.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task NumericSchema()
    {
        await using var stream = new MemoryStream("[{\"v\":1},{\"v\":1.5},{\"v\":2}]"u8.ToArray());
        var rows = await stream.QueryJsonAutoAsync(SampleSize, Limit, AutoSql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows[0]["v"]).IsEqualTo(1M);
        await Assert.That(rows[LastRow]["v"]).IsEqualTo((decimal)SampleSize);
    }

    /// <summary>Mixed and null-only columns retain JSON and late incompatible scalars fail.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task FrozenCategories()
    {
        var column = new JsonAutoColumn("v");
        column.Observe(null);
        column.Observe(1L);
        column.Observe((long)SampleSize);
        column.Observe(Fraction);
        column.Observe(true);
        foreach (var item in new object[] { "x", true, false, 1L, Fraction, System.Text.Json.JsonElement.Parse("{}") })
        {
            await Assert.That(column.Read(new Dictionary<string, object?> { ["v"] = item }) is System.Text.Json.JsonElement).IsTrue();
        }

        var nullColumn = new JsonAutoColumn("v");
        await Assert.That(nullColumn.Read(new Dictionary<string, object?> { ["v"] = false }) is System.Text.Json.JsonElement).IsTrue();
        var integer = new JsonAutoColumn("v");
        integer.Observe(1L);
        await Assert.That(() => integer.Read(new Dictionary<string, object?> { ["v"] = true })).Throws<System.Text.Json.JsonException>();
    }
}
