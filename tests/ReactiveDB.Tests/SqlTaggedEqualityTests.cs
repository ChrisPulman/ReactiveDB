// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks equality of tuple and tagged union keys.</summary>
public sealed class SqlTaggedEqualityTests
{
    /// <summary>Expected number of distinct keys.</summary>
    private const int DistinctKeys = 2;

    /// <summary>Nested integer value used in equal keys.</summary>
    private const int NestedValue = 2;

    /// <summary>Equivalent decimal value.</summary>
    private const decimal NestedDecimal = 2M;

    /// <summary>Different nested value.</summary>
    private const int OtherValue = 3;

    /// <summary>Union tag and its case variant.</summary>
    private const string NumberTag = "Number";

    /// <summary>Case variant of the union tag.</summary>
    private const string LowerNumberTag = "number";

    /// <summary>Nested tuple fields use SQL numeric equality and matching hashes.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task TupleValuesCompareByContents()
    {
        var first = new SqlTuple([1, new SqlTuple([NestedValue, null])]);
        var equal = new SqlTuple([1L, new SqlTuple([NestedDecimal, null])]);
        var different = new SqlTuple([1, new SqlTuple([OtherValue, null])]);
        await Assert.That(first.Equals(equal)).IsTrue();
        await Assert.That(equal.Equals(first)).IsTrue();
        await Assert.That(first.GetHashCode()).IsEqualTo(equal.GetHashCode());
        await Assert.That(first.Equals(different)).IsFalse();
        await Assert.That(first.Equals(new SqlTuple([1]))).IsFalse();
        await Assert.That(Matches(first, null)).IsFalse();
    }

    /// <summary>Union tags ignore case and members use nested SQL equality and hashes.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task UnionValuesCompareByTagAndMember()
    {
        var first = Union(NumberTag, new SqlTuple([1, new object?[] { NestedValue }]));
        var equal = Union(LowerNumberTag, new SqlTuple([1L, new object?[] { NestedDecimal }]));
        var differentTag = Union("other", new SqlTuple([1, new object?[] { NestedValue }]));
        var differentMember = Union(LowerNumberTag, new SqlTuple([1, new object?[] { OtherValue }]));
        await Assert.That(first.Equals(equal)).IsTrue();
        await Assert.That(equal.Equals(first)).IsTrue();
        await Assert.That(first.GetHashCode()).IsEqualTo(equal.GetHashCode());
        await Assert.That(first.Equals(differentTag)).IsFalse();
        await Assert.That(first.Equals(differentMember)).IsFalse();
        await Assert.That(Union(NumberTag, null).Equals(Union(LowerNumberTag, null))).IsTrue();
        await Assert.That(Union(NumberTag, null).Equals(null)).IsFalse();
    }

    /// <summary>Prevents comparison of an untagged payload with a typed key.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task MixedDomains()
    {
        var tuple = new SqlTuple([1]);
        var union = new SqlUnion.Value("item", 1);
        object?[] list = [1];
        await Assert.That(SqlKeyComparer.Equal(list, tuple, 0)).IsFalse();
        await Assert.That(SqlKeyComparer.Equal(tuple, list, 0)).IsFalse();
        await Assert.That(SqlKeyComparer.Equal(1, union, 0)).IsFalse();
        await Assert.That(SqlKeyComparer.Equal(union, 1, 0)).IsFalse();
        await Assert.That(SqlKeyComparer.Equal(tuple, union, 0)).IsFalse();
        await Assert.That(SqlKeyComparer.Equal(union, tuple, 0)).IsFalse();
    }

    /// <summary>Distinct and grouped keys deduplicate equal nested values.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task DistinctAndGroupingUseValueEquality()
    {
        object?[] tuples = [new SqlTuple([1, new SqlTuple([NestedValue])]), new SqlTuple([1L, new SqlTuple([NestedDecimal])]), new SqlTuple([1, new SqlTuple([OtherValue])])];
        object?[] unions = [Union("Tag", new SqlTuple([1])), Union("tag", new SqlTuple([1L])), Union("other", new SqlTuple([1]))];
        await CheckGroupsAsync(tuples);
        await CheckGroupsAsync(unions);
    }

    /// <summary>Equal converted values conflict as primary keys without publishing the duplicate.</summary>
    /// <param name="declaration">Key type.</param>
    /// <param name="first">Initial SQL key expression.</param>
    /// <param name="duplicate">Equivalent SQL key expression.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("TUPLE(INTEGER, VARCHAR)", "ROW(1, 'a')", "ROW('1', 'a')")]
    [Arguments("UNION(Number INTEGER, text VARCHAR)", "union_value(Number := 1)", "union_value(number := '1')")]
    public async Task PrimaryKeyRejectsEquivalentValues(string declaration, string first, string duplicate)
    {
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync($"CREATE TABLE keyed (id {declaration} PRIMARY KEY)", token);
        _ = await db.ExecuteSqlAsync($"INSERT INTO keyed VALUES ({first})", token);
        var before = db.Current;
        await Assert.That(async () => await db.ExecuteSqlAsync($"INSERT INTO keyed VALUES ({duplicate})", token)).Throws<InvalidOperationException>();
        await Assert.That(db.Current).IsSameReferenceAs(before);
        var count = await db.Current.QuerySql("SELECT id FROM keyed", token).CountAsync();
        await Assert.That(count).IsEqualTo(1);
    }

    /// <summary>Creates a runtime union without normalizing the supplied tag.</summary>
    /// <param name="tag">Active tag.</param>
    /// <param name="member">Active member.</param>
    /// <returns>Tagged value.</returns>
    private static object Union(string tag, object? member) => SqlUnion.Pack<object>([tag], [_ => member])(new())!;

    /// <summary>Invokes value equality for a possibly null comparison target.</summary>
    /// <param name="value">Value to compare.</param>
    /// <param name="other">Comparison target.</param>
    /// <returns>Whether the values match.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static bool Matches(object value, object? other) => value.Equals(other);

    /// <summary>Checks DISTINCT and GROUP BY using mapped values.</summary>
    /// <param name="values">Key values.</param>
    /// <returns>Completion.</returns>
    private static async Task CheckGroupsAsync(object?[] values)
    {
        var columns = new Dictionary<string, Func<object?, object?>> { ["v"] = static value => value };
        var distinct = await values.ToAsyncEnumerable().QuerySql("SELECT DISTINCT v FROM items", columns).CountAsync();
        var groups = await values.ToAsyncEnumerable().QuerySql("SELECT v, count(*) FROM items GROUP BY v", columns).CountAsync();
        await Assert.That(distinct).IsEqualTo(DistinctKeys);
        await Assert.That(groups).IsEqualTo(DistinctKeys);
    }
}
