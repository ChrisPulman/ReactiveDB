// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks SQL ordering for nested tuple and tagged union values.</summary>
public sealed class SqlTaggedOrderTests
{
    /// <summary>Tuples compare by the first differing field and then by length.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task TupleOrder()
    {
        const int first = 1;
        const int second = 2;
        var prefix = new SqlTuple([first]);
        var lower = new SqlTuple([first, second]);
        var higher = new SqlTuple([second, first]);
        var equal = new SqlTuple([first, second]);
        await Assert.That(SqlComparison.Compare(prefix, lower)).IsLessThan(0);
        await Assert.That(SqlComparison.Compare(lower, prefix)).IsGreaterThan(0);
        await Assert.That(SqlComparison.Compare(lower, higher)).IsLessThan(0);
        await Assert.That(SqlComparison.Compare(lower, equal)).IsEqualTo(0);
        await Assert.That(SqlComparison.Compare(new SqlTuple([first, null]), lower)).IsGreaterThan(0);
        await Assert.That(SqlComparison.Compare(new SqlTuple([first, null]), new SqlTuple([first, null]))).IsEqualTo(0);
    }

    /// <summary>Union tags use ordinal case-insensitive order before payloads.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task UnionTags()
    {
        const int value = 1;
        var alpha = new SqlUnion.Value("Alpha", value);
        var same = new SqlUnion.Value("aLPHA", value);
        var beta = new SqlUnion.Value("beta", "incompatible payload");
        await Assert.That(SqlComparison.Compare(alpha, same)).IsEqualTo(0);
        await Assert.That(SqlComparison.Compare(alpha, beta)).IsLessThan(0);
        await Assert.That(SqlComparison.Compare(beta, alpha)).IsGreaterThan(0);
        await Assert.That(SqlComparison.Compare(alpha, null)).IsLessThan(0);
        await Assert.That(SqlComparison.Compare(null, alpha)).IsGreaterThan(0);
    }

    /// <summary>Equal union tags compare nested payloads using SQL null ordering.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RecursivePayloads()
    {
        const int first = 1;
        const int second = 2;
        var lower = new SqlUnion.Value("pair", new SqlTuple([first, new SqlUnion.Value("item", first)]));
        var higher = new SqlUnion.Value("PAIR", new SqlTuple([first, new SqlUnion.Value("ITEM", second)]));
        var activeNull = new SqlUnion.Value("pair", null);
        await Assert.That(SqlComparison.Compare(lower, higher)).IsLessThan(0);
        await Assert.That(SqlComparison.Compare(higher, lower)).IsGreaterThan(0);
        await Assert.That(SqlComparison.Compare(activeNull, lower)).IsGreaterThan(0);
        await Assert.That(SqlComparison.Compare(activeNull, new SqlUnion.Value("PAIR", null))).IsEqualTo(0);
    }

    /// <summary>Incompatible field or payload types reject comparison.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task IncompatibleValues()
    {
        const int value = 1;
        var numeric = new SqlTuple([value]);
        var text = new SqlTuple(["one"]);
        await Assert.That(() => SqlComparison.Compare(numeric, text)).Throws<InvalidOperationException>();
        await Assert.That(static () => SqlComparison.Compare(new SqlUnion.Value("x", value), new SqlUnion.Value("X", "one")))
            .Throws<InvalidOperationException>();
        await Assert.That(() => SqlComparison.Compare(numeric, new SqlUnion.Value("x", value))).Throws<InvalidOperationException>();
    }
}
