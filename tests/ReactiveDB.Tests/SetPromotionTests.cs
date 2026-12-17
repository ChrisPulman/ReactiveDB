// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks common numeric types across SQL set operands.</summary>
public sealed class SetPromotionTests
{
    /// <summary>Catalog field declaration.</summary>
    private const string TypeKey = "column_type";

    /// <summary>First operand label.</summary>
    private const string ValueKey = "value";

    /// <summary>Promotes literal and range values before returning or comparing rows.</summary>
    /// <param name="operation">Set operation.</param>
    /// <param name="reverse">Whether the range is the first operand.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("UNION ALL", false)]
    [Arguments("UNION ALL", true)]
    [Arguments("UNION", false)]
    [Arguments("UNION", true)]
    [Arguments("UNION ALL BY NAME", false)]
    [Arguments("UNION ALL BY NAME", true)]
    [Arguments("UNION BY NAME", false)]
    [Arguments("UNION BY NAME", true)]
    [Arguments("INTERSECT", false)]
    [Arguments("INTERSECT", true)]
    [Arguments("EXCEPT", false)]
    [Arguments("EXCEPT", true)]
    public async Task LiteralAndRange(string operation, bool reverse)
    {
        var db = new Database();
        const string literal = "SELECT 0 AS value";
        const string range = "SELECT range AS value FROM range(1)";
        var query = reverse ? $"{range} {operation} {literal}" : $"{literal} {operation} {range}";
        var rows = await db.Current.QuerySql(query, CancellationToken.None).ToArrayAsync();
        const int pair = 2;
        var expectedCount = operation.Contains("ALL", StringComparison.Ordinal) ? pair : 1;
        if (operation == "EXCEPT")
        {
            expectedCount = 0;
        }

        await Assert.That(rows.Length).IsEqualTo(expectedCount);
        foreach (var row in rows)
        {
            await Assert.That(row[ValueKey]).IsEqualTo((object)0L);
        }

        var schema = await db.Current.QuerySql($"DESCRIBE {query}", CancellationToken.None).SingleAsync();
        await Assert.That(schema[TypeKey]).IsEqualTo("BIGINT");
    }

    /// <summary>Uses declared targets through empty inputs, aliases, nested queries, and CTAS.</summary>
    /// <param name="target">Wider numeric target.</param>
    /// <param name="predicate">Whether the input returns a row.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("BIGINT", "TRUE")]
    [Arguments("BIGINT", "FALSE")]
    [Arguments("DOUBLE", "TRUE")]
    [Arguments("DOUBLE", "FALSE")]
    [Arguments("DECIMAL(12,4)", "TRUE")]
    [Arguments("DECIMAL(12,4)", "FALSE")]
    public async Task DeclaredTargets(string target, string predicate)
    {
        var db = new Database();
        var query = $"SELECT CAST(NULL AS {target}) AS value WHERE {predicate} UNION ALL SELECT 1 AS other WHERE FALSE";
        var schema = await db.Current.QuerySql($"DESCRIBE SELECT value AS renamed FROM ({query}) t", CancellationToken.None).SingleAsync();
        await Assert.That(schema[TypeKey]).IsEqualTo(target == "DECIMAL(12,4)" ? "DECIMAL(14,4)" : target);
        _ = await db.ExecuteSqlAsync($"CREATE TABLE retained AS {query}", CancellationToken.None);
        var retained = await db.Current.QuerySql("DESCRIBE retained", CancellationToken.None).SingleAsync();
        await Assert.That(retained[TypeKey]).IsEqualTo(target == "DECIMAL(12,4)" ? "DECIMAL(14,4)" : target);
    }

    /// <summary>Converts chained numeric operands using their common output type.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task ChainedTypes()
    {
        var db = new Database();
        const string query = "SELECT 1 AS value UNION ALL SELECT CAST(1 AS BIGINT) AS value UNION ALL SELECT CAST(1 AS DOUBLE) AS value";
        var rows = await db.Current.QuerySql(query, CancellationToken.None).ToArrayAsync();
        foreach (var row in rows)
        {
            await Assert.That(row[ValueKey]).IsEqualTo((object)1D);
        }

        var schema = await db.Current.QuerySql($"DESCRIBE {query}", CancellationToken.None).SingleAsync();
        await Assert.That(schema[TypeKey]).IsEqualTo("DOUBLE");
    }
}
