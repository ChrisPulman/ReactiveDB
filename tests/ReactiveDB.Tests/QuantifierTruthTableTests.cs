// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks comparison quantifiers against their three-valued reduction.</summary>
public sealed class QuantifierTruthTableTests
{
    /// <summary>Exhausts operators, quantifiers, null operands, and subsets of ordered values.</summary>
    /// <param name="operation">Operator.</param>
    /// <param name="mode">Quantifier.</param>
    /// <returns>Test task.</returns>
    [Test]
    [Arguments("=", "ANY")]
    [Arguments("=", "SOME")]
    [Arguments("=", "ALL")]
    [Arguments("!=", "ANY")]
    [Arguments("!=", "SOME")]
    [Arguments("!=", "ALL")]
    [Arguments("<>", "ANY")]
    [Arguments("<>", "SOME")]
    [Arguments("<>", "ALL")]
    [Arguments("<", "ANY")]
    [Arguments("<", "SOME")]
    [Arguments("<", "ALL")]
    [Arguments("<=", "ANY")]
    [Arguments("<=", "SOME")]
    [Arguments("<=", "ALL")]
    [Arguments(">", "ANY")]
    [Arguments(">", "SOME")]
    [Arguments(">", "ALL")]
    [Arguments(">=", "ANY")]
    [Arguments(">=", "SOME")]
    [Arguments(">=", "ALL")]
    public async Task ExhaustiveTruthTable(string operation, string mode)
    {
        const int subsetCount = 16;
        int?[] values = [null, 0, 1, 2];
        foreach (var left in values)
        {
            for (var mask = 0; mask < subsetCount; mask++)
            {
                await Check(operation, mode, values, left, mask);
            }
        }
    }

    /// <summary>Recomputes each quantified input for its correlated outer row.</summary>
    /// <param name="mode">Comparison quantifier.</param>
    /// <returns>Test task.</returns>
    [Test]
    [Arguments("ANY")]
    [Arguments("SOME")]
    [Arguments("ALL")]
    public async Task Correlated(string mode)
    {
        const int count = 3;
        var sql = $"SELECT a.i, a.i = {mode} (SELECT b.j FROM range(3) b(j) WHERE b.j <= a.i) AS answer FROM range(3) a(i)";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(count);
        foreach (var row in rows)
        {
            await Assert.That(row["answer"]).IsEqualTo(mode != "ALL" || Equals(row["i"], 0L));
        }
    }

    /// <summary>Rejects malformed comparisons and subqueries with invalid column counts.</summary>
    /// <param name="expression">Invalid expression.</param>
    /// <returns>Test task.</returns>
    [Test]
    [Arguments("1 = ANY (SELECT 1, 2)")]
    [Arguments("1 = ALL (VALUES (1, 2))")]
    [Arguments("1 = SOME ()")]
    [Arguments("1 ANY (SELECT 1)")]
    [Arguments("1 == ANY (SELECT 1)")]
    [Arguments("1 = ANY (SELECT 1, )")]
    public async Task RejectsInvalid(string expression) =>
        await Assert.That(async () => await new Database().Current.QuerySql($"SELECT {expression} AS answer", CancellationToken.None).ToArrayAsync()).Throws<FormatException>();

    /// <summary>Checks a subset in projections and filters.</summary>
    /// <param name="operation">Operator.</param>
    /// <param name="mode">Quantifier.</param>
    /// <param name="values">Candidates.</param>
    /// <param name="left">Left value.</param>
    /// <param name="mask">Subset mask.</param>
    /// <returns>Test task.</returns>
    private static async Task Check(string operation, string mode, int?[] values, int? left, int mask)
    {
        bool? expected = mode == "ALL";
        var literals = new List<string>();
        for (var index = 0; index < values.Length; index++)
        {
            if ((mask & (1 << index)) == 0)
            {
                continue;
            }

            var right = values[index];
            literals.Add($"({right?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "NULL"})");
            var comparison = Compare(operation, left, right);
            expected = mode == "ALL" ? expected & comparison : expected | comparison;
        }

        var input = literals.Count == 0 ? "SELECT i FROM range(0) t(i)" : $"VALUES {string.Join(", ", literals)}";
        var operand = left?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "NULL";
        var expression = $"{operand} {operation} {mode} ({input})";
        var database = new Database().Current;
        var row = await database.QuerySql($"SELECT {expression} AS answer", CancellationToken.None).SingleAsync();
        await Assert.That(row["answer"]).IsEqualTo(expected);
        await Assert.That(await database.QuerySql($"SELECT 1 WHERE {expression}", CancellationToken.None).CountAsync()).IsEqualTo(expected == true ? 1 : 0);
    }

    /// <summary>Compares nullable operands.</summary>
    /// <param name="operation">Operator.</param>
    /// <param name="left">Left value.</param>
    /// <param name="right">Right value.</param>
    /// <returns>SQL truth value.</returns>
    private static bool? Compare(string operation, int? left, int? right) =>
        left is null || right is null ? null : operation switch
        {
            "=" => left == right,
            "!=" or "<>" => left != right,
            "<" => left < right,
            "<=" => left <= right,
            ">" => left > right,
            _ => left >= right,
        };
}
