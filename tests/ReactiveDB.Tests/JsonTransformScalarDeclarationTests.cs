// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks literal scalar JSON transformation declarations without observed values.</summary>
public sealed class JsonTransformScalarDeclarationTests
{
    /// <summary>Retains the declared scalar type in empty and all-null tables.</summary>
    /// <param name="function">Transformation function.</param>
    /// <param name="type">Literal target declaration.</param>
    /// <param name="expected">Canonical SQL type.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("json_transform", "INTEGER", "INTEGER")]
    [Arguments("from_json", "VARCHAR", "VARCHAR")]
    [Arguments("json_transform_strict", "DECIMAL(12,4)", "DECIMAL(12,4)")]
    [Arguments("from_json_strict", "BOOLEAN", "BOOLEAN")]
    [Arguments("json_transform", "DATE", "DATE")]
    [Arguments("from_json", "DECIMAL(8,2)", "DECIMAL(8,2)")]
    [Arguments("json_transform_strict", "BOOLEAN", "BOOLEAN")]
    [Arguments("from_json_strict", "DATE", "DATE")]
    public async Task LiteralScalarSchema(string function, string type, string expected)
    {
        var database = new Database();
        var expression = $"{function}('null', '\"{type}\"')";
        foreach (var predicate in new[] { "FALSE", "TRUE" })
        {
            _ = await database.ExecuteSqlAsync($"CREATE TABLE transformed AS SELECT {expression} AS value WHERE {predicate}", CancellationToken.None);
            var schema = await database.Current.QuerySql("DESCRIBE transformed", CancellationToken.None).SingleAsync();
            await Assert.That(schema["column_type"]).IsEqualTo(expected);
            var rows = await database.Current.QuerySql("SELECT value FROM transformed", CancellationToken.None).ToArrayAsync();
            await Assert.That(rows.Length).IsEqualTo(predicate == "TRUE" ? 1 : 0);
            if (rows.Length > 0)
            {
                await Assert.That(rows[0]["value"]).IsNull();
            }

            _ = await database.ExecuteSqlAsync("DROP TABLE transformed", CancellationToken.None);
        }
    }
}
