// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Locks down ASOF comparison grammar and cardinality.</summary>
public sealed class SqlAsOfBindingTests
{
    /// <summary>Diagnostic for a condition without an ordering comparison.</summary>
    private const string NoOrdering = "Expected one ordering comparison (>=, >, <=, or <).";

    /// <summary>Diagnostic for a second ordering comparison.</summary>
    private const string Multiple = "Only one ordering comparison is allowed.";

    /// <summary>Rejects predicates that cannot define a single nearest match with a diagnostic quoting the condition.</summary>
    /// <param name="condition">Invalid comparison expression.</param>
    /// <param name="detail">Reason following the quoted condition.</param>
    /// <returns>The test operation.</returns>
    [Test]
    [Arguments("a.tick = b.tick", NoOrdering)]
    [Arguments("a.id = b.id AND a.tick IS NOT DISTINCT FROM b.tick", NoOrdering)]
    [Arguments("a.tick >= b.tick AND a.id < b.id", Multiple)]
    [Arguments("b.tick <= a.tick AND b.id > a.id", Multiple)]
    [Arguments("(a.tick > b.tick) AND (a.id <= b.id)", Multiple)]
    [Arguments("a.tick >= b.tick OR a.id = b.id", "Unsupported predicate at 'OR'; combine comparisons with AND.")]
    [Arguments("a.tick >= b.tick AND (a.id = b.id OR a.id = b.tick)", "Expected ')' in comparison.")]
    [Arguments("a.tick >= b.tick AND a.id != b.id", "Unsupported operator '!='; use =, IS NOT DISTINCT FROM or one of >=, >, <=, <.")]
    [Arguments("a.tick >= b.tick AND a.id <> b.id", "Unsupported operator '<>'; use =, IS NOT DISTINCT FROM or one of >=, >, <=, <.")]
    [Arguments("a.tick >= b.tick AND a.id LIKE b.id", "Unsupported operator 'LIKE'; use =, IS NOT DISTINCT FROM or one of >=, >, <=, <.")]
    [Arguments("a.tick BETWEEN b.id AND b.tick", "Unsupported operator 'BETWEEN'; use =, IS NOT DISTINCT FROM or one of >=, >, <=, <.")]
    [Arguments("a.tick >= b.tick AND a.id IS DISTINCT FROM b.id", "Expected 'NOT' in comparison.")]
    [Arguments("a.tick >= b.tick AND a.id IS NULL", "Expected 'NOT' in comparison.")]
    [Arguments("a.tick >= b.tick AND NOT a.id = b.id", "Expected a column or literal, found 'NOT'.")]
    [Arguments("a.tick >= b.tick AND a.id = 1", "Operands must reference an input column.")]
    [Arguments("a.tick >= 1", "Operands must reference an input column.")]
    [Arguments("a.tick >= a.id", "Comparisons must use columns from opposite inputs.")]
    [Arguments("a.tick + b.tick >= b.id", "An operand cannot combine both sides of the join.")]
    public async Task InvalidConditionsAreRejected(string condition, string detail)
    {
        var sql = $"SELECT * FROM (VALUES (1, 2)) a(id,tick) ASOF JOIN (VALUES (1, 2)) b(id,tick) ON {condition}";
        var error = await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
        await Assert.That(error!.Message).IsEqualTo($"Invalid ASOF condition '{condition}': {detail}");
    }

    /// <summary>Rejects ASOF joins that omit the condition or request a cross product.</summary>
    /// <param name="tail">Join clause.</param>
    /// <param name="message">Expected diagnostic.</param>
    /// <returns>The test operation.</returns>
    [Test]
    [Arguments("ASOF JOIN (VALUES (1)) b(tick)", "Expected exactly one of ON, USING, NATURAL or CROSS.")]
    [Arguments("ASOF CROSS JOIN (VALUES (1)) b(tick)", "ASOF requires an ordered comparison.")]
    public async Task MissingConditionIsRejected(string tail, string message)
    {
        var sql = $"SELECT * FROM (VALUES (1)) a(tick) {tail}";
        var error = await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
        await Assert.That(error!.Message).IsEqualTo(message);
    }

    /// <summary>Duplicate times produce one match while null order values remain unmatched.</summary>
    /// <returns>The test operation.</returns>
    [Test]
    public async Task DuplicateAndNullTimesPreserveCardinality()
    {
        const string sql = "SELECT a.id, b.tick AS matched FROM (VALUES (1, 2), (2, NULL)) a(id,tick)"
            + " ASOF LEFT JOIN (VALUES (2), (2), (NULL)) b(tick) ON b.tick <= a.tick ORDER BY a.id";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        const int expectedCount = 2;
        await Assert.That(rows.Length).IsEqualTo(expectedCount);
        await Assert.That(rows[0]["matched"]).IsEqualTo(expectedCount);
        await Assert.That(rows[1]["matched"]).IsNull();
    }
}
