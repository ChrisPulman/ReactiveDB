// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks normalization of SQL variant values.</summary>
public sealed class SqlVariantNormalizeTests
{
    /// <summary>Result field.</summary>
    private const string Normalized = "normalized";

    /// <summary>Preserves scalar and nested values and reports a variant result type.</summary>
    /// <param name="expression">Expression producing the original variant.</param>
    /// <param name="type">Expected variant type description.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("CAST(42 AS VARIANT)", "INT32")]
    [Arguments("CAST(CAST('12345678901234567890123456789012345678901234567890' AS BIGNUM) AS VARIANT)", "BIGNUM")]
    [Arguments("CAST([1,NULL,3] AS VARIANT)", "ARRAY(3)")]
    [Arguments("CAST(struct_pack(z := [1,NULL], a := struct_pack(y := 2, x := 'text')) AS VARIANT)", "OBJECT(a, z)")]
    public async Task PreservesValues(string expression, string type)
    {
        var sql = "SELECT v AS original, variant_normalize(v) AS normalized, typeof(variant_normalize(v)) AS result_type, "
            + $"variant_typeof(variant_normalize(v)) AS detail FROM (SELECT {expression} AS v) t";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();

        await Assert.That(row[Normalized]).IsTypeOf<Variant>();
        await Assert.That(row[Normalized]).IsEqualTo(row["original"]);
        await Assert.That(row["result_type"]).IsEqualTo("VARIANT");
        await Assert.That(row["detail"]).IsEqualTo(type);
    }

    /// <summary>Preserves embedded null characters in a variant string.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task EmbeddedNull()
    {
        const string input = "before\0after";
        const string sql = $"SELECT variant_normalize(CAST('{input}' AS VARIANT)) AS normalized";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();

        await Assert.That(row[Normalized]).IsTypeOf<Variant>();
        await Assert.That(((Variant)row[Normalized]!).Value).IsEqualTo(input);
    }

    /// <summary>Propagates SQL null, including a null explicitly cast to variant.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task SqlNull() =>
        GroupingAssertions.CheckAsync(
            "SELECT variant_normalize(NULL), variant_normalize(CAST(NULL AS VARIANT)), typeof(variant_normalize(CAST(NULL AS VARIANT)))",
            [[null, null, "VARIANT"]]);

    /// <summary>Rejects calls with an incorrect number of arguments.</summary>
    /// <param name="sql">Malformed SQL statement.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SELECT variant_normalize()")]
    [Arguments("SELECT variant_normalize(1, 2)")]
    public async Task InvalidArity(string sql) =>
        await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
}
