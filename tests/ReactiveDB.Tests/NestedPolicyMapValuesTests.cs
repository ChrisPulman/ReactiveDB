// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks recursive conversion policies for map values.</summary>
public sealed class NestedPolicyMapValuesTests
{
    /// <summary>Expected converted value.</summary>
    private const int Two = 2;

    /// <summary>Reports the full one-based path to a failed nested map value.</summary>
    /// <param name="input">Source expression.</param>
    /// <param name="target">Target type.</param>
    /// <param name="message">Expected conversion diagnostic.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("MAP(['a', 'b'], [STRUCT_PACK(field := ['1']), STRUCT_PACK(field := ['bad'])])", "MAP(VARCHAR, STRUCT(field INTEGER[]))", "Cannot convert nested value at $[2].value.field[1].")]
    [Arguments("MAP(['a'], [STRUCT_PACK(field := [['1'], ['2', 'bad']])])", "MAP(VARCHAR, STRUCT(field INTEGER[][]))", "Cannot convert nested value at $[1].value.field[2][2].")]
    [Arguments("MAP(['a', 'b'], [[STRUCT_PACK(field := '1')], [STRUCT_PACK(field := 'bad')]])", "MAP(VARCHAR, STRUCT(field INTEGER)[])", "Cannot convert nested value at $[2].value[1].field.")]
    public async Task StrictCastReportsNestedValuePath(string input, string target, string message) =>
        await Assert.That(async () => await new Database().Current.QuerySql($"SELECT CAST({input} AS {target}) AS value", CancellationToken.None).SingleAsync())
            .Throws<FormatException>().WithMessage(message);

    /// <summary>Returns null for the whole map when a nested value fails conversion.</summary>
    /// <param name="input">Source expression.</param>
    /// <param name="target">Target type.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("MAP(['a', 'b'], [STRUCT_PACK(field := ['1']), STRUCT_PACK(field := ['bad'])])", "MAP(VARCHAR, STRUCT(field INTEGER[]))")]
    [Arguments("MAP(['a'], [STRUCT_PACK(field := [['1'], ['2', 'bad']])])", "MAP(VARCHAR, STRUCT(field INTEGER[][]))")]
    [Arguments("MAP(['a', 'b'], [[STRUCT_PACK(field := '1')], [STRUCT_PACK(field := 'bad')]])", "MAP(VARCHAR, STRUCT(field INTEGER)[])")]
    public async Task TryCastNullsWholeMapOnNestedValueFailure(string input, string target)
    {
        var row = await new Database().Current.QuerySql($"SELECT TRY_CAST({input} AS {target}) AS value", CancellationToken.None).SingleAsync();
        await Assert.That(row["value"]).IsNull();
    }

    /// <summary>Preserves null elements while converting valid map values.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task TryCastPreservesValidAndNullNestedValues()
    {
        const string sql = "SELECT MAP_EXTRACT_VALUE(item, 'a')['field'][1] AS value, "
            + "MAP_EXTRACT_VALUE(item, 'a')['field'][2] AS missing "
            + "FROM (SELECT TRY_CAST(MAP(['a'], [STRUCT_PACK(field := ['2', NULL])]) "
            + "AS MAP(VARCHAR, STRUCT(field INTEGER[]))) AS item) t";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row["value"]).IsEqualTo(Two);
        await Assert.That(row["missing"]).IsNull();
    }
}
