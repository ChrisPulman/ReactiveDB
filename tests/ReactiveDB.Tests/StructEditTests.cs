// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies immutable struct updates and ordered concatenation.</summary>
public sealed class StructEditTests
{
    /// <summary>Value of the second field.</summary>
    private const int Two = 2;

    /// <summary>Value of the third field.</summary>
    private const int Three = 3;

    /// <summary>Checks replacement, append order and original row isolation.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Updates()
    {
        const string sql = "SELECT s['a'], struct_update(s, A := 2, c := NULL)['a'], "
            + "struct_extract_at(struct_update(s, A := 2, c := 3), 3), "
            + "struct_insert(s, c := [3])['c'][1], struct_update(s, b := NULL)['b'], "
            + "struct_extract_at(struct_concat(s, struct_pack(c := 3)),3), "
            + "struct_concat(s)['b'] FROM (SELECT struct_pack(a := 1, b := 2) AS s) t";
        await GroupingAssertions.CheckAsync(sql, [[1, Two, Three, Three, null, Three, Two]]);
    }

    /// <summary>Exposes edited fields to recursive expansion.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Expansion()
    {
        const string sql = "SELECT unnest(struct_concat(struct_update(struct_pack(x := 1), X := 2), "
            + "struct_insert(struct_pack(y := 1), z := struct_pack(inner_value := 3))), recursive := true)";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row["x"]).IsEqualTo(Two);
        await Assert.That(row["y"]).IsEqualTo(1);
        await Assert.That(row["inner_value"]).IsEqualTo(Three);
    }

    /// <summary>Mapped dictionaries are copied without mutating the caller's object.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task MappedFields()
    {
        var original = new Dictionary<string, object?> { ["x"] = 1 };
        var fields = new Dictionary<string, Func<int, object?>> { ["v"] = _ => original };
        var data = Enumerable.Range(0, 1).ToAsyncEnumerable();
        const string sql = "SELECT struct_update(v, X := 2)['x'] AS a, struct_concat(v, struct_pack(y := 3))['y'] AS b FROM t";
        var row = await data.QuerySql(sql, fields, CancellationToken.None).SingleAsync();
        await Assert.That(row["a"]).IsEqualTo(Two);
        await Assert.That(row["b"]).IsEqualTo(Three);
        await Assert.That(original["x"]).IsEqualTo(1);
        await Assert.That(async () => await data.QuerySql("SELECT struct_insert(v, X := 2) FROM t", fields, CancellationToken.None).SingleAsync()).Throws<FormatException>();
    }

    /// <summary>Rejects duplicate inserted names and invalid operands.</summary>
    /// <param name="expression">Invalid expression.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("struct_insert(struct_pack(a := 1), A := 2)")]
    [Arguments("struct_update(struct_pack(a := 1), b := 1, B := 2)")]
    [Arguments("struct_update(1, a := 1)")]
    [Arguments("struct_insert(NULL, a := 1)")]
    [Arguments("struct_concat()")]
    [Arguments("struct_concat(NULL)")]
    [Arguments("struct_concat(struct_pack(a := 1), struct_pack(A := 2))")]
    public async Task Invalid(string expression) =>
        await Assert.That(async () => await new Database().Current.QuerySql($"SELECT {expression} AS result", CancellationToken.None).SingleAsync()).Throws<FormatException>();
}
