// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;

namespace ReactiveDB.Tests;

/// <summary>Checks nullable row groups preserve SQL three-valued predicate semantics during pruning.</summary>
public sealed class ParquetNullablePruningTests
{
    /// <summary>Compares nullable scans with and without statistics pruning and checks actual matching values.</summary>
    /// <param name="predicate">SQL predicate.</param>
    /// <param name="expected">Expected non-null values in fixture order.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("x NOT BETWEEN 2 AND 41", "1,42")]
    [Arguments("x NOT BETWEEN 1 AND 42", "")]
    [Arguments("x NOT BETWEEN NULL AND 41", "42")]
    [Arguments("x IN (1,NULL)", "1")]
    [Arguments("x IN (NULL,42)", "42")]
    [Arguments("x NOT IN (1,NULL)", "")]
    [Arguments("x NOT IN (NULL)", "")]
    [Arguments("(x IN (1,NULL) OR x = 42) AND x > 0", "1,42")]
    [Arguments("(x = 1 OR x NOT IN (42,NULL)) AND (x < 2 OR x > 40)", "1")]
    [Arguments("(x NOT BETWEEN 2 AND 41 AND x IN (42,NULL)) OR x = 1", "1,42")]
    public async Task NullablePredicatesPreserveResults(string predicate, string expected)
    {
        var enabled = await ReadAsync(predicate, true);
        var disabled = await ReadAsync(predicate, false);
        await Assert.That(enabled).IsEqualTo(disabled);
        await Assert.That(enabled).IsEqualTo(expected);
    }

    /// <summary>Executes one predicate with an independent nullable fixture and a selected pruning policy.</summary>
    /// <param name="predicate">Complete residual predicate.</param>
    /// <param name="pruning">Whether row-group statistics may exclude data.</param>
    /// <returns>Rendered selected values.</returns>
    private static async Task<string> ReadAsync(string predicate, bool pruning)
    {
        await using var stream = ParquetPruningTests.Fixture(nullable: true);
        var options = new ParquetScanOptions { EnableRowGroupPruning = pruning };
        var rows = await stream.QueryParquetAsync($"SELECT x FROM read_parquet('input') WHERE {predicate}", null, options, CancellationToken.None).ToArrayAsync();
        var values = new List<string>();
        foreach (var row in rows)
        {
            await Assert.That(row["x"]).IsNotNull();
            values.Add(Convert.ToString(row["x"], CultureInfo.InvariantCulture)!);
        }

        return string.Join(',', values);
    }
}
