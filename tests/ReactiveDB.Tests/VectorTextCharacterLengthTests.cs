// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;

namespace ReactiveDB.Tests;

/// <summary>Checks vectorized character-length predicates and SQL null semantics.</summary>
public sealed class VectorTextCharacterLengthTests
{
    /// <summary>Expected count of two.</summary>
    private const int Two = 2;

    /// <summary>Expected count of three.</summary>
    private const int Three = 3;

    /// <summary>Expected count of four.</summary>
    private const int Four = 4;

    /// <summary>Expected count of five.</summary>
    private const int Five = 5;

    /// <summary>Number of non-null input strings.</summary>
    private const int Six = 6;

    /// <summary>Number of generated rows spanning two batches and a tail.</summary>
    private const int MultiBatchRows = 4099;

    /// <summary>Number of generated single-scalar strings.</summary>
    private const int SingleScalarRows = 1366;

    /// <summary>All character-length aliases handle scalar counts, comparisons and nulls.</summary>
    /// <param name="function">Character-length function name.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("LENGTH")]
    [Arguments("CHAR_LENGTH")]
    [Arguments("CHARACTER_LENGTH")]
    [Arguments("LEN")]
    public async Task ComparisonsAndBoundaries(string function)
    {
        var db = await CreateAsync();
        var measure = $"{function}(s)";
        (string Predicate, int Count)[] cases =
        [
            ($"{measure} = 0", 1),
            ($"{measure} = 1", Three),
            ($"{measure} <> 1", Three),
            ($"{measure} != 1", Three),
            ($"{measure} < 1", 1),
            ($"{measure} <= 1", Four),
            ($"{measure} > 1", Two),
            ($"{measure} >= 1", Five),
            ($"0 = {measure}", 1),
            ($"1 <> {measure}", Three),
            ($"1 != {measure}", Three),
            ($"1 < {measure}", Two),
            ($"1 <= {measure}", Five),
            ($"1 > {measure}", 1),
            ($"1 >= {measure}", Four),
            ($"NOT ({measure} = 1)", Three),
            ($"{measure} BETWEEN 1 AND 2", Four),
            ($"{measure} NOT BETWEEN 1 AND 2", Two),
            ($"{measure} BETWEEN 0 AND 0", 1),
            ($"{measure} > 9223372036854775807", 0),
            ($"-9223372036854775808 < {measure}", Six),
            ($"{measure} = 1 AND s = '😀'", 1),
            ($"{measure} = 2 AND s = 'e\u0301'", 1),
            ($"id < 0 AND {measure} >= 0", 0),
        ];
        foreach (var (predicate, expected) in cases)
        {
            var result = await SqlVectorizedFixture.AssertEquivalentAsync(db, $"SELECT COUNT(*) AS n FROM t WHERE {predicate}", SqlVectorizedFixture.FilteredAggregate);
            await Assert.That(result.StartsWith('!')).IsFalse();
            await Assert.That(result).IsEqualTo($"n=Int64:{expected.ToString(CultureInfo.InvariantCulture)};\n");
        }
    }

    /// <summary>Aggregate-local masks exclude nulls and preserve independent length tests.</summary>
    /// <param name="function">Character-length function name.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("LENGTH")]
    [Arguments("CHAR_LENGTH")]
    [Arguments("CHARACTER_LENGTH")]
    [Arguments("LEN")]
    public async Task AggregateFiltersUseCharacterCounts(string function)
    {
        var db = await CreateAsync();
        var sql = $"SELECT COUNT(*) FILTER (WHERE {function}(s) = 1) AS single_count, "
            + $"COUNT(*) FILTER (WHERE NOT ({function}(s) <= 1)) AS longer_count, "
            + $"COUNT(*) FILTER (WHERE {function}(s) = 0) AS empty_count FROM t";
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(db, sql, SqlVectorizedFixture.LocalAggregate);
        await Assert.That(result.StartsWith('!')).IsFalse();
        await Assert.That(result).IsEqualTo("single_count=Int64:3;longer_count=Int64:2;empty_count=Int64:1;\n");
    }

    /// <summary>Supplementary characters and nulls remain distinct across batch boundaries.</summary>
    /// <param name="function">Character-length function name.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("LENGTH")]
    [Arguments("CHAR_LENGTH")]
    [Arguments("CHARACTER_LENGTH")]
    [Arguments("LEN")]
    public async Task CountsScalarsAcrossBatches(string function)
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE t (s VARCHAR)", CancellationToken.None);
        var count = MultiBatchRows.ToString(CultureInfo.InvariantCulture);
        _ = await db.ExecuteSqlAsync(
            $"INSERT INTO t SELECT CASE WHEN i % 3 = 0 THEN '' WHEN i % 3 = 1 THEN '😀' ELSE NULL END FROM range({count}) r(i)",
            CancellationToken.None);
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(db, $"SELECT COUNT(*) AS n FROM t WHERE {function}(s) = 1", SqlVectorizedFixture.FilteredAggregate);
        await Assert.That(result.StartsWith('!')).IsFalse();
        await Assert.That(result).IsEqualTo($"n=Int64:{SingleScalarRows.ToString(CultureInfo.InvariantCulture)};\n");
    }

    /// <summary>Builds empty, BMP, supplementary, combining and null text inputs.</summary>
    /// <returns>The populated database.</returns>
    private static async Task<Database> CreateAsync()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE t (id INTEGER, s VARCHAR)", CancellationToken.None);
        _ = await db.ExecuteSqlAsync(
            "INSERT INTO t VALUES (1, ''), (2, 'a'), (3, '😀'), (4, 'e\u0301'), (5, 'a😀b'), (6, '漢'), (7, NULL)",
            CancellationToken.None);
        return db;
    }
}
