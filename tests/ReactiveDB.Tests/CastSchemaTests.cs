// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks declared scalar cast types without relying on observed values.</summary>
public sealed class CastSchemaTests
{
    /// <summary>Retains declared types for empty and null-valued casts.</summary>
    /// <param name="expression">Projection with an explicit target.</param>
    /// <param name="expected">Canonical target.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("CAST(NULL AS VARCHAR)", "VARCHAR")]
    [Arguments("TRY_CAST('bad' AS BIGINT)", "BIGINT")]
    [Arguments("NULL::BOOLEAN", "BOOLEAN")]
    [Arguments("CAST(NULL AS DECIMAL(12,4))", "DECIMAL(12,4)")]
    [Arguments("CAST(NULL AS NUMERIC(10, 2))", "DECIMAL(10,2)")]
    [Arguments("NULL::DECIMAL(8)", "DECIMAL(8,0)")]
    [Arguments("NULL::DECIMAL(7,2)[]", "DECIMAL(7,2)[]")]
    [Arguments("CAST(CAST(NULL AS INTEGER) AS DOUBLE)", "DOUBLE")]
    public async Task DeclaredTarget(string expression, string expected)
    {
        const string typeName = "column_type";
        var db = new Database();
        var fields = await db.Current.QuerySql($"DESCRIBE SELECT {expression} AS value", CancellationToken.None).SingleAsync();
        await Assert.That(fields[typeName]).IsEqualTo(expected);
        var derived = await db.Current.QuerySql($"DESCRIBE SELECT renamed AS final_value FROM (SELECT {expression} AS renamed) t", CancellationToken.None).SingleAsync();
        await Assert.That(derived[typeName]).IsEqualTo(expected);
        var scalar = await db.Current.QuerySql($"DESCRIBE SELECT CAST((SELECT NULL) AS {expected}) AS a", CancellationToken.None).SingleAsync();
        await Assert.That(scalar[typeName]).IsEqualTo(expected);
        foreach (var predicate in new[] { "TRUE", "FALSE" })
        {
            _ = await db.ExecuteSqlAsync($"CREATE TABLE retained AS SELECT {expression} AS value WHERE {predicate}", CancellationToken.None);
            var schema = await db.Current.QuerySql("DESCRIBE retained", CancellationToken.None).SingleAsync();
            await Assert.That(schema[typeName]).IsEqualTo(expected);
            _ = await db.ExecuteSqlAsync("DROP TABLE retained", CancellationToken.None);
        }
    }
}
