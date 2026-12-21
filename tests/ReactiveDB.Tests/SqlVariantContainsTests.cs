// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exercises recursive structural variant containment.</summary>
public sealed class SqlVariantContainsTests
{
    /// <summary>An array that does not contain a null.</summary>
    private static readonly object?[] FalseOnly = [false];

    /// <summary>Finds scalars recursively among values without treating object keys as values.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RecursiveValuesAndKeys()
    {
        const int childValue = 7;
        const int missingValue = 8;
        IReadOnlyDictionary<string, object?> source = new Dictionary<string, object?> { ["only-key"] = new object?[] { "first", new Dictionary<string, object?> { ["child"] = childValue } } };

        await Assert.That(SqlVariantContains.Test(source, (long)childValue)).IsTrue();
        await Assert.That(SqlVariantContains.Test(source, "first")).IsTrue();
        await Assert.That(SqlVariantContains.Test(source, "only-key")).IsFalse();
        await Assert.That(SqlVariantContains.Test(source, "child")).IsFalse();
        await Assert.That(SqlVariantContains.Test(source, missingValue)).IsFalse();
    }

    /// <summary>Matches object subsets recursively with ordinal keys and exact nested structure.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ObjectSubsets()
    {
        const string outerKey = "outer";
        const int otherValue = 2;
        const int matchedValue = 3;
        var inner = new Dictionary<string, object?> { ["a"] = 1, ["b"] = new object?[] { otherValue, matchedValue } };
        IReadOnlyDictionary<string, object?> source = new Dictionary<string, object?> { [outerKey] = inner, ["extra"] = true };
        IReadOnlyDictionary<string, object?> subset = new Dictionary<string, object?> { [outerKey] = new Dictionary<string, object?> { ["b"] = new object?[] { matchedValue } } };
        IReadOnlyDictionary<string, object?> wrongKey = new Dictionary<string, object?> { ["Outer"] = 1 };
        IReadOnlyDictionary<string, object?> wrongValue = new Dictionary<string, object?> { [outerKey] = new Dictionary<string, object?> { ["a"] = otherValue } };

        await Assert.That(SqlVariantContains.Test(source, subset)).IsTrue();
        await Assert.That(SqlVariantContains.Test(source, wrongKey)).IsFalse();
        await Assert.That(SqlVariantContains.Test(source, wrongValue)).IsFalse();
        await Assert.That(SqlVariantContains.Test(source, new Dictionary<string, object?>())).IsTrue();
    }

    /// <summary>Matches unordered array subsets including nested objects and rejects missing members.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ArraySubsets()
    {
        const int objectValue = 2;
        const int extraPropertyValue = 3;
        const int extraArrayValue = 4;
        const int matchedArrayValue = 5;
        object?[] source = [1, new Dictionary<string, object?> { ["x"] = objectValue, ["y"] = extraPropertyValue }, new object?[] { extraArrayValue, matchedArrayValue }];
        object?[] subset = [new object?[] { matchedArrayValue }, new Dictionary<string, object?> { ["x"] = (long)objectValue }, 1];
        object?[] absent = [1, 6];

        await Assert.That(SqlVariantContains.Test(source, subset)).IsTrue();
        await Assert.That(SqlVariantContains.Test(source, absent)).IsFalse();
        await Assert.That(SqlVariantContains.Test(source, Array.Empty<object?>())).IsTrue();
        await Assert.That(SqlVariantContains.Test(1, Array.Empty<object?>())).IsFalse();
    }

    /// <summary>Distinguishes nested nulls and scalar categories while comparing exact numeric values.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NullAndScalars()
    {
        object?[] source = [null, false, 1, "1"];
        await Assert.That(SqlVariantContains.Test(source, null)).IsTrue();
        await Assert.That(SqlVariantContains.Test(FalseOnly, null)).IsFalse();
        await Assert.That(SqlVariantContains.Test(null, null)).IsTrue();
        await Assert.That(SqlVariantContains.Test(1, 1L)).IsTrue();
        await Assert.That(SqlVariantContains.Test(1, "1")).IsFalse();
        await Assert.That(SqlVariantContains.Test(false, true)).IsFalse();
    }

    /// <summary>Evaluates containment and SQL null propagation through SQL expressions.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SqlContainment()
    {
        const string sql = "SELECT VARIANT_CONTAINS(CAST([1,2,3] AS VARIANT), CAST([3,1] AS VARIANT)) AS subset, "
            + "VARIANT_CONTAINS(CAST([1,2,3] AS VARIANT), CAST(4 AS VARIANT)) AS absent, "
            + "VARIANT_CONTAINS(CAST([1,NULL] AS VARIANT), CAST(1 AS VARIANT)) AS present, "
            + "VARIANT_CONTAINS(NULL, CAST(1 AS VARIANT)) AS null_source, "
            + "VARIANT_CONTAINS(CAST(1 AS VARIANT), NULL) AS null_target";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That((bool)row["subset"]!).IsTrue();
        await Assert.That((bool)row["absent"]!).IsFalse();
        await Assert.That((bool)row["present"]!).IsTrue();
        await Assert.That(row["null_source"]).IsNull();
        await Assert.That(row["null_target"]).IsNull();
    }
}
