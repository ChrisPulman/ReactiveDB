// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks exact decimal COPY round trips through textual formats.</summary>
public sealed class SqlCopyExactDecimalTests
{
    /// <summary>Number of signed input values.</summary>
    private const long RowCount = 2;

    /// <summary>Checks file text and imported values against independently specified decimal digits.</summary>
    /// <param name="file">Relative output file name.</param>
    /// <param name="exportOptions">COPY TO options.</param>
    /// <param name="importOptions">COPY FROM options.</param>
    /// <param name="declaration">Decimal column type.</param>
    /// <param name="value">Positive fixed-point value; its negative is also tested.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("values.csv", "", "", "DECIMAL(19,9)", "1234567890.123456789")]
    [Arguments("values.jsonl", "", "", "DECIMAL(19,9)", "1234567890.123456789")]
    [Arguments("values.json", "(FORMAT json, ARRAY true)", "(FORMAT json)", "DECIMAL(19,9)", "1234567890.123456789")]
    [Arguments("values.csv", "", "", "DECIMAL(38,18)", "12345678901234567890.123456789012345678")]
    [Arguments("values.jsonl", "", "", "DECIMAL(38,18)", "12345678901234567890.123456789012345678")]
    [Arguments("values.json", "(FORMAT json, ARRAY true)", "(FORMAT json)", "DECIMAL(38,18)", "12345678901234567890.123456789012345678")]
    public async Task SignedDecimalRoundTrips(string file, string exportOptions, string importOptions, string declaration, string value)
    {
        using var root = new TransferRoot();
        _ = await root.ExecuteAsync($"CREATE TABLE src (id INTEGER, amount {declaration})");
        _ = await root.ExecuteAsync($"INSERT INTO src VALUES (1, CAST('{value}' AS {declaration})), (2, CAST('-{value}' AS {declaration}))");
        await CheckValuesAsync(root.Database.Current, "src", value);

        await Assert.That(await root.ExecuteAsync($"COPY src TO '{file}' {exportOptions}")).IsEqualTo(RowCount);
        var text = await File.ReadAllTextAsync(root.Combine(file));
        await Assert.That(text).Contains(value).And.Contains($"-{value}");

        _ = await root.ExecuteAsync($"CREATE TABLE dst (id INTEGER, amount {declaration})");
        await Assert.That(await root.ExecuteAsync($"COPY dst FROM '{file}' {importOptions}")).IsEqualTo(RowCount);
        await CheckValuesAsync(root.Database.Current, "dst", value);
    }

    /// <summary>Checks both ordered values as exact decimal text.</summary>
    /// <param name="snapshot">Database snapshot.</param>
    /// <param name="table">Fixture table name.</param>
    /// <param name="value">Expected positive decimal text.</param>
    /// <returns>Test completion.</returns>
    private static async Task CheckValuesAsync(DatabaseSnapshot snapshot, string table, string value)
    {
        var rows = await snapshot.QuerySql($"SELECT CAST(amount AS VARCHAR) AS v FROM {table} ORDER BY id", CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo((int)RowCount);
        await Assert.That(rows[0]["v"]).IsEqualTo(value);
        await Assert.That(rows[1]["v"]).IsEqualTo($"-{value}");
    }
}
