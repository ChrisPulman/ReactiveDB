// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks signed text measures without changing ordinary numeric comparisons.</summary>
public sealed class VectorTextComparisonTests
{
    /// <summary>All supported comparison spellings.</summary>
    private static readonly string[] Comparisons = ["=", "<>", "!=", "<", "<=", ">", ">="];

    /// <summary>Negative, zero and positive thresholds.</summary>
    private static readonly string[] Thresholds = ["-1", "0", "2"];

    /// <summary>Every comparison supports either operand order and signed thresholds.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task SignedComparisonsAndReversedOperands()
    {
        var database = await CreateAsync();
        foreach (var comparison in Comparisons)
        {
            foreach (var threshold in Thresholds)
            {
                await CheckAsync(database, $"LENGTH(s) {comparison} {threshold} AND n >= -2");
                await CheckAsync(database, $"{threshold} {comparison} LENGTH(s) AND -2 <= n");
                await CheckAsync(database, $"INSTR(s, 'a') {comparison} {threshold} OR n < -1");
                await CheckAsync(database, $"{threshold} {comparison} INSTR(s, 'a') OR -1 > n");
            }
        }
    }

    /// <summary>Nested NOT and range predicates preserve precedence and null propagation.</summary>
    /// <param name="predicate">Compound WHERE predicate.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("NOT (LENGTH(s) NOT BETWEEN -1 AND 2) AND n >= -2")]
    [Arguments("NOT NOT (LENGTH(s) BETWEEN 0 AND 2) OR n < -1")]
    [Arguments("LENGTH(s) NOT BETWEEN 2 AND -1 AND n <> 0")]
    [Arguments("NOT (INSTR(s, 'a') BETWEEN -1 AND 0 OR n = -2)")]
    [Arguments("LENGTH(s) BETWEEN -2 AND 2 AND n BETWEEN -1 AND 1 OR n = -2")]
    public async Task NestedNegationAndBetween(string predicate) => await CheckAsync(await CreateAsync(), predicate);

    /// <summary>Function aliases remain callable when direct columns use the same names.</summary>
    /// <param name="function">Supported unary measure spelling.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("LENGTH")]
    [Arguments("CHAR_LENGTH")]
    [Arguments("CHARACTER_LENGTH")]
    [Arguments("LEN")]
    [Arguments("STRLEN")]
    [Arguments("BIT_LENGTH")]
    public async Task MeasureAliasesAndFunctionNamedColumns(string function)
    {
        var database = await CreateAsync();
        await CheckAsync(database, $"{function}({function}) >= 0 AND n <= 1");
        await CheckAsync(database, "STRPOS(instr, 'a') >= 0 AND INSTR(strpos, 'a') >= 0");
    }

    /// <summary>Compares row execution and both batch modes while requiring actual lowering.</summary>
    /// <param name="database">Fixture database.</param>
    /// <param name="predicate">WHERE expression.</param>
    /// <returns>Verification completion.</returns>
    private static async Task CheckAsync(Database database, string predicate)
    {
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(database, $"SELECT COUNT(*) AS c FROM t WHERE {predicate}", SqlVectorizedFixture.FilteredAggregate);
        await Assert.That(result.StartsWith('!')).IsFalse();
    }

    /// <summary>Creates nullable text, function-name columns and signed numeric values.</summary>
    /// <returns>Deterministic fixture database.</returns>
    private static async Task<Database> CreateAsync()
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync(
            "CREATE TABLE t (s VARCHAR, n INTEGER, length VARCHAR, char_length VARCHAR, character_length VARCHAR, len VARCHAR, strlen VARCHAR, bit_length VARCHAR, instr VARCHAR, strpos VARCHAR)",
            CancellationToken.None);
        _ = await database.ExecuteSqlAsync(
            "INSERT INTO t SELECT s, n, s AS a, s AS b, s AS c, s AS d, s AS e, s AS f, s AS g, s AS h FROM (VALUES (NULL,-2), ('',-1), ('a',0), ('ba',1), ('xyz',2)) v(s,n)",
            CancellationToken.None);
        return database;
    }
}
