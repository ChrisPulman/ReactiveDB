// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks collection scalar signatures against the function catalog and execution.</summary>
public sealed class SignatureMapsTests
{
    /// <summary>Expected sample payload.</summary>
    private const int Sample = 7;

    /// <summary>Expected fallback payload.</summary>
    private const int Fallback = 9;

    /// <summary>Exposes map, struct and union functions with their implemented result and operand types.</summary>
    /// <param name="name">SQL function name.</param>
    /// <param name="result">Catalog result type.</param>
    /// <param name="first">First parameter name.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("map_contains", "BOOLEAN", "map")]
    [Arguments("element_at", "ANY", "map")]
    [Arguments("struct_keys", "VARCHAR[]", "record")]
    [Arguments("struct_indexof", "INTEGER", "record")]
    [Arguments("union_tag", "VARCHAR", "union")]
    [Arguments("union_extract", "ANY", "union")]
    public async Task CatalogSignatures(string name, string result, string first)
    {
        var sql = $"SELECT function_type, return_type, parameters[1] AS first_name, parameter_types[1] AS first_type FROM reactivedb_functions() WHERE function_name = '{name}'";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(rows[0]["function_type"]).IsEqualTo("scalar");
        await Assert.That(rows[0]["return_type"]).IsEqualTo(result);
        await Assert.That(rows[0]["first_name"]).IsEqualTo(first);
        await Assert.That(rows[0]["first_type"]).IsEqualTo("ANY");
    }

    /// <summary>Records both empty and two-list constructors and both switch arities.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task OptionalArities()
    {
        const int binary = 2;
        const int ternary = 3;
        await GroupingAssertions.CheckAsync(
            "SELECT array_length(parameters) FROM reactivedb_functions() WHERE function_name = 'map' ORDER BY array_length(parameters)",
            [[0], [binary]]);
        await GroupingAssertions.CheckAsync(
            "SELECT array_length(parameters) FROM reactivedb_functions() WHERE function_name = 'switch' ORDER BY array_length(parameters)",
            [[binary], [ternary]]);
    }

    /// <summary>Executes representative functions from each registered family.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RegisteredFunctionsExecute()
    {
        const string sql = "SELECT map_extract_value(map(['a'],[7]),'a') AS m, "
            + "struct_extract(struct_pack(a := 7),'a') AS s, union_tag(union_value(a := 7)) AS tag, "
            + "union_extract(union_value(a := 7),'a') AS member, switch('b',map(['a'],[7]),9) AS fallback";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row["m"]).IsEqualTo(Sample);
        await Assert.That(row["s"]).IsEqualTo(Sample);
        await Assert.That(row["tag"]).IsEqualTo("a");
        await Assert.That(row["member"]).IsEqualTo(Sample);
        await Assert.That(row["fallback"]).IsEqualTo(Fallback);
    }
}
