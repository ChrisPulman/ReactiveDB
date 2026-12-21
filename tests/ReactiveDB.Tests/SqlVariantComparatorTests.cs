// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exercises SQL variant comparator keys and their ordering.</summary>
public sealed class SqlVariantComparatorTests
{
    /// <summary>Checks the result type and propagation of a SQL null.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ResultTypeAndNull()
    {
        var db = new Database();
        var row = await db.Current.QuerySql(
            "SELECT variant_comparator(CAST(1 AS VARIANT)) AS value, variant_comparator(NULL) AS missing",
            CancellationToken.None).SingleAsync();
        await Assert.That(row["value"]).IsTypeOf<Blob>();
        await Assert.That(row["missing"]).IsNull();
        var schema = await db.Current.QuerySql(
            "DESCRIBE SELECT variant_comparator(CAST(1 AS VARIANT)) AS value",
            CancellationToken.None).SingleAsync();
        await Assert.That(schema["column_type"]).IsEqualTo("BLOB");
    }

    /// <summary>Equivalent values yield equal keys across exact and floating representations.</summary>
    /// <param name="left">First variant expression.</param>
    /// <param name="right">Second variant expression.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("CAST(1::TINYINT AS VARIANT)", "CAST(1::BIGINT AS VARIANT)")]
    [Arguments("CAST(1::INTEGER AS VARIANT)", "CAST(1.00::DECIMAL(8,2) AS VARIANT)")]
    [Arguments("CAST(1::REAL AS VARIANT)", "CAST(1::DOUBLE AS VARIANT)")]
    [Arguments("CAST(struct_pack(z := [1,2], a := struct_pack(y := 2, x := 1)) AS VARIANT)", "CAST(struct_pack(a := struct_pack(x := 1, y := 2), z := [1,2]) AS VARIANT)")]
    public async Task EquivalentValues(string left, string right)
    {
        var row = await new Database().Current.QuerySql(
            $"SELECT variant_comparator({left}) AS lhs, variant_comparator({right}) AS rhs",
            CancellationToken.None).SingleAsync();
        await Assert.That(row["lhs"]).IsTypeOf<Blob>();
        await Assert.That(row["rhs"]).IsTypeOf<Blob>();
        await Assert.That(row["lhs"]).IsEqualTo(row["rhs"]);
    }

    /// <summary>Unequal and nested values produce keys in structural order.</summary>
    /// <param name="lower">Expression expected to sort first.</param>
    /// <param name="higher">Expression expected to sort second.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("CAST(-2 AS VARIANT)", "CAST(-1 AS VARIANT)")]
    [Arguments("CAST(1 AS VARIANT)", "CAST(2 AS VARIANT)")]
    [Arguments("CAST([[1,2],[3,4]] AS VARIANT)", "CAST([[1,2],[3,5]] AS VARIANT)")]
    [Arguments("CAST(struct_pack(a := struct_pack(x := 1, y := 2)) AS VARIANT)", "CAST(struct_pack(a := struct_pack(x := 1, y := 3)) AS VARIANT)")]
    public async Task StructuralOrder(string lower, string higher)
    {
        var row = await new Database().Current.QuerySql(
            $"SELECT variant_comparator({lower}) AS lhs, variant_comparator({higher}) AS rhs",
            CancellationToken.None).SingleAsync();
        await Assert.That(row["lhs"]).IsTypeOf<Blob>();
        await Assert.That(row["rhs"]).IsTypeOf<Blob>();
        var comparison = ((Blob)row["lhs"]!).Bytes.SequenceCompareTo(((Blob)row["rhs"]!).Bytes);
        await Assert.That(comparison).IsLessThan(0);
    }

    /// <summary>Exact and floating numeric domains have distinct keys.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ExactAndFloatingAreDistinct()
    {
        var row = await new Database().Current.QuerySql(
            "SELECT variant_comparator(CAST(1 AS VARIANT)) AS exact, variant_comparator(CAST(1::DOUBLE AS VARIANT)) AS approximate",
            CancellationToken.None).SingleAsync();
        await Assert.That(row["exact"]).IsTypeOf<Blob>();
        await Assert.That(row["approximate"]).IsTypeOf<Blob>();
        await Assert.That(row["exact"]).IsNotEqualTo(row["approximate"]);
    }

    /// <summary>Rejects an invalid number of arguments.</summary>
    /// <param name="sql">Statement with invalid arity.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SELECT variant_comparator()")]
    [Arguments("SELECT variant_comparator(1,2)")]
    public async Task InvalidArity(string sql) =>
        await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
}
