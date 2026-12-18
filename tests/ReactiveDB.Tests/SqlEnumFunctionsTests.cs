// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exercises enum functions over typed source bindings.</summary>
public sealed class SqlEnumFunctionsTests
{
    /// <summary>Test catalog.</summary>
    private const string Catalog = "catalog";

    /// <summary>Final mood label.</summary>
    private const string Happy = "happy";

    /// <summary>Lower inclusive range.</summary>
    private static readonly string[] Lower = ["sad", "ok"];

    /// <summary>Upper inclusive range.</summary>
    private static readonly string[] Upper = ["ok", Happy];

    /// <summary>Singleton inclusive range.</summary>
    private static readonly string[] Same = ["ok"];

    /// <summary>Verifies declaration order, codes, nulls, and range bounds.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task TypedFunctions()
    {
        var domain = new SqlEnumDomain(Catalog, "main", "mood", ["sad", "ok", Happy]);
        object[] inputs = [domain.CreateValue("ok"), domain.CreateValue(null)];
        var columns = new Dictionary<string, Func<object, object?>> { ["v"] = static row => row };
        var rows = await inputs.ToAsyncEnumerable().QuerySql(
            "SELECT enum_code(v) AS c, enum_first(v) AS f, enum_last(v) AS l, enum_range(v) AS r, "
            + "enum_range_boundary(NULL,v) AS lo, enum_range_boundary(v,NULL) AS hi, enum_range_boundary(v,v) AS same FROM inputs", columns).ToArrayAsync();
        await Assert.That(rows[0]["c"]).IsEqualTo(1);
        await Assert.That(rows[1]["c"]).IsNull();
        foreach (var row in rows)
        {
            await Assert.That(row["f"]).IsEqualTo("sad");
            await Assert.That(row["l"]).IsEqualTo(Happy);
            await Assert.That((IReadOnlyList<string>)row["r"]!).IsEquivalentTo(domain.Labels);
        }

        await Assert.That((IReadOnlyList<string>)rows[0]["lo"]!).IsEquivalentTo(Lower);
        await Assert.That((IReadOnlyList<string>)rows[0]["hi"]!).IsEquivalentTo(Upper);
        await Assert.That((IReadOnlyList<string>)rows[0]["same"]!).IsEquivalentTo(Same);
        await Assert.That((IReadOnlyList<string>)rows[1]["same"]!).IsEquivalentTo(domain.Labels);
    }

    /// <summary>Rejects untyped values, invalid arity, and different domains.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task InvalidFunctions()
    {
        foreach (var sql in new[]
        {
            "SELECT enum_code()", "SELECT enum_first(1,2)", "SELECT enum_last()",
            "SELECT enum_range()", "SELECT enum_range_boundary(1)", "SELECT enum_code(NULL)",
            "SELECT enum_first('x')", "SELECT enum_range_boundary(NULL,NULL)", "SELECT enum_range_boundary(1,NULL)", "SELECT enum_range_boundary(NULL,1)",
        })
        {
            await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
        }

        var first = new SqlEnumDomain(Catalog, "main", "one", ["a", "b"]);
        var second = new SqlEnumDomain(Catalog, "main", "two", ["a", "b"]);
        var columns = new Dictionary<string, Func<object, object?>> { ["a"] = _ => first.CreateValue("a"), ["b"] = _ => second.CreateValue(null) };
        await Assert.That(async () => await new object[] { new() }.ToAsyncEnumerable().QuerySql("SELECT enum_range_boundary(a,b) FROM inputs", columns).ToArrayAsync()).Throws<FormatException>();
        columns["b"] = _ => first.CreateValue("b");
        var rows = await new object[] { new() }.ToAsyncEnumerable().QuerySql("SELECT enum_range_boundary(b,a) AS r FROM inputs", columns).ToArrayAsync();
        await Assert.That((IReadOnlyList<string>)rows[0]["r"]!).IsEmpty();
        foreach (var sql in new[] { "SELECT enum_range_boundary(a,1) FROM inputs", "SELECT enum_range_boundary(1,a) FROM inputs" })
        {
            await Assert.That(async () => await new object[] { new() }.ToAsyncEnumerable().QuerySql(sql, columns).ToArrayAsync()).Throws<FormatException>();
        }
    }
}
