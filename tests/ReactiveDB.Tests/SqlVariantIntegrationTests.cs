// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exercises detached storage, comparison and SQL conversion together.</summary>
public sealed class SqlVariantIntegrationTests
{
    /// <summary>Equivalent numeric trees retain equal hash codes across leaf types.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task StructuralKeys()
    {
        var source = new object?[] { Variant.Create(1) };
        var tree = Variant.Create(new System.Collections.Hashtable { ["x"] = new ArraySegment<object?>(source) });
        source[0] = null;
        var other = Variant.Create(new Dictionary<string, object?> { ["x"] = new object?[] { 1M } });
        await Assert.That(tree.Equals((object)other)).IsTrue();
        await Assert.That(tree.GetHashCode()).IsEqualTo(other.GetHashCode());
        await Assert.That(tree.Equals((object)"x")).IsFalse();
        await Assert.That(tree.Equals(Variant.Create(1))).IsFalse();
        await Assert.That(ReferenceEquals(tree, Variant.Create(tree))).IsTrue();
        await Assert.That(SqlVariantTypes.Detail(new ExactDecimal(1, 0))).IsEqualTo("DECIMAL(1, 0)");
    }

    /// <summary>Missing children are different from embedded nulls.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Missing()
    {
        var embedded = Variant.Create(null);
        var missing = SqlVariantPath.Extract(embedded.Value, "child");
        await Assert.That(embedded.Equals(missing)).IsFalse();
        await Assert.That(() => SqlComparison.Compare(embedded, "x")).Throws<InvalidOperationException>();
    }

    /// <summary>Checks embedded null, absent children and invalid scalar conversions.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task Conversion() =>
        GroupingAssertions.CheckAsync(
            "SELECT CAST(variant_extract(v,1) AS INTEGER), TRY_CAST(variant_extract(v,2) AS INTEGER), "
            + "CAST(variant_extract(v,3) AS INTEGER), variant_type(CAST(variant_extract(v,1) AS VARIANT)), "
            + "CAST(CAST(variant_extract(v,1) AS VARIANT) AS INTEGER), "
            + "variant_exists(v,['$[0]',NULL])[2] FROM (SELECT CAST([NULL,'x'] AS VARIANT) AS v) t",
            [[null, null, null, "VARIANT_NULL", null, null]]);

    /// <summary>Direct scalar conversion checks null, missing and non-object selectors.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task Members() =>
        GroupingAssertions.CheckAsync(
            "SELECT CAST(variant_extract(v,'id') AS INTEGER), CAST(variant_extract(v,'absent') AS INTEGER), "
            + "CAST(variant_extract(v,NULL) AS INTEGER), CAST(variant_extract(NULL,'id') AS INTEGER), "
            + "CAST(variant_extract(1,'id') AS INTEGER), variant_extract(NULL,'id'), variant_extract(v,NULL) "
            + "FROM (SELECT CAST(struct_pack(id := 1) AS VARIANT) AS v) t",
            [[1, null, null, null, null, null, null]]);

    /// <summary>Checks structured equality and numeric ordering through SQL.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task Comparison() =>
        GroupingAssertions.CheckAsync(
            "SELECT CAST([1] AS VARIANT) = CAST([1] AS VARIANT), CAST(1 AS VARIANT) < CAST(2 AS VARIANT)",
            [[true, true]]);
}
