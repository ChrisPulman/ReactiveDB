// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks general aggregate signatures against real SQL execution.</summary>
public sealed class SignatureAggregatesTests
{
    /// <summary>Advertised aggregate aliases expose their return type and execute with the documented arity.</summary>
    /// <param name="name">Registered aggregate name.</param>
    /// <param name="type">Advertised result declaration.</param>
    /// <param name="expression">Representative invocation.</param>
    /// <param name="expected">Expected invocation result after text conversion.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("count_if", "BIGINT", "count_if(i > 1)", "1")]
    [Arguments("bool_and", "BOOLEAN", "CAST(bool_and(i > 0) AS INTEGER)", "1")]
    [Arguments("product", "DOUBLE", "product(i)", "2")]
    [Arguments("min_by", "ANY", "min_by(i,i)", "1")]
    [Arguments("listagg", "VARCHAR", "listagg(i,';' ORDER BY i)", "1;2")]
    public async Task AdvertisedAggregatesExecute(string name, string type, string expression, string expected)
    {
        var db = new Database();
        var token = CancellationToken.None;
        var metadata = await db.Current.QuerySql(
            $"SELECT function_type, return_type FROM reactivedb_functions() WHERE function_name = '{name}'",
            token).ToArrayAsync();
        await Assert.That(metadata.Length).IsGreaterThan(0);
        foreach (var row in metadata)
        {
            await Assert.That(row["function_type"]).IsEqualTo("aggregate");
            if (name != "min_by")
            {
                await Assert.That(row["return_type"]).IsEqualTo(type);
            }
        }

        var actual = await db.Current.QuerySql($"SELECT CAST({expression} AS VARCHAR) AS result FROM (VALUES (1),(2)) t(i)", token).SingleAsync();
        await Assert.That(actual["result"]).IsEqualTo(expected);
    }

    /// <summary>Ranked extrema and list collection metadata retain their list result shape.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ListResultSignatures()
    {
        var db = new Database();
        var token = CancellationToken.None;
        var row = await db.Current.QuerySql("SELECT return_type FROM reactivedb_functions() WHERE function_name = 'array_agg'", token).SingleAsync();
        await Assert.That(row["return_type"]).IsEqualTo("ANY[]");
        const string sql = "SELECT array_agg(i ORDER BY i DESC)[1] AS collected, max(i,2)[2] AS ranked FROM (VALUES (1),(2)) t(i)";
        var actual = await db.Current.QuerySql(sql, token).SingleAsync();
        const int two = 2;
        await Assert.That(actual["collected"]).IsEqualTo(two);
        await Assert.That(actual["ranked"]).IsEqualTo(1);
    }
}
