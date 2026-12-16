// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections;

namespace ReactiveDB.Tests;

/// <summary>Checks struct expansion in SQL projections.</summary>
public sealed class StructExpansionTests
{
    /// <summary>Expected count of two.</summary>
    private const int Two = 2;

    /// <summary>Expected count of three.</summary>
    private const int Three = 3;

    /// <summary>Number of output columns alongside both scalars.</summary>
    private const int Four = 4;

    /// <summary>Value projected before the struct.</summary>
    private const int Before = 9;

    /// <summary>Value projected after the struct.</summary>
    private const int After = 8;

    /// <summary>First field name.</summary>
    private const string A = "a";

    /// <summary>Second field name.</summary>
    private const string B = "b";

    /// <summary>Column name in a description result.</summary>
    private const string ColumnName = "column_name";

    /// <summary>Expected projection order.</summary>
    private static readonly string[] Labels = ["before_value", "a", "b", "after_value"];

    /// <summary>Expands fields in order alongside scalar expressions and quoted commas.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ExpandsFieldsAlongsideScalars()
    {
        const string sql = "SELECT 9 AS before_value, unnest(struct_pack(a := 1, b := 'test, value')), 8 AS after_value";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        var row = rows[0];
        await Assert.That(row.Count).IsEqualTo(Four);
        var index = 0;
        foreach (var key in row.Keys)
        {
            await Assert.That(key).IsEqualTo(Labels[index]);
            index++;
        }

        await Assert.That(row["before_value"]).IsEqualTo(Before);
        await Assert.That(row[A]).IsEqualTo(1);
        await Assert.That(row[B]).IsEqualTo("test, value");
        await Assert.That(row["after_value"]).IsEqualTo(After);
    }

    /// <summary>Retains list fields as one cell and reads values from each source row.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task UsesSourceColumnsAndListFields()
    {
        const string sql = "SELECT unnest(struct_pack(number := n, items := [n, NULL])) FROM (VALUES (1),(2)) t(n)";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(Two);
        await Assert.That(rows[0]["number"]).IsEqualTo(1);
        await Assert.That(rows[1]["number"]).IsEqualTo(Two);
        var items = (IList)rows[1]["items"]!;
        await Assert.That(items.Count).IsEqualTo(Two);
        await Assert.That(items[0]).IsEqualTo(Two);
        await Assert.That(items[1]).IsNull();
    }

    /// <summary>Expands a struct returned by a derived table column.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ExpandsStructColumn()
    {
        const string sql = "SELECT unnest(item) FROM (SELECT struct_pack(a := n, b := 'row') AS record_value FROM (VALUES (1),(2)) t(n)) q(item)";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(Two);
        await Assert.That(rows[0][A]).IsEqualTo(1);
        await Assert.That(rows[1][A]).IsEqualTo(Two);
        await Assert.That(rows[1][B]).IsEqualTo("row");
    }

    /// <summary>Leaves nested structs intact without recursive expansion.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NonRecursiveStruct()
    {
        const string sql = "SELECT unnest(struct_pack(a := 1, nested := struct_pack(b := 2)))";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row[A]).IsEqualTo(1);
        var nested = (IReadOnlyDictionary<string, object?>)row["nested"]!;
        await Assert.That(nested[B]).IsEqualTo(Two);
    }

    /// <summary>Recursively expands nested structs and honors a depth limit.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RecursiveAndDepthLimited()
    {
        const string input = "struct_pack(a := 1, nested := struct_pack(b := 2, inner := struct_pack(c := 3)))";
        var snapshot = new Database().Current;
        var recursive = await snapshot.QuerySql($"SELECT unnest({input}, recursive := true)", CancellationToken.None).SingleAsync();
        await Assert.That(recursive.Count).IsEqualTo(Three);
        await Assert.That(recursive[A]).IsEqualTo(1);
        await Assert.That(recursive[B]).IsEqualTo(Two);
        await Assert.That(recursive["c"]).IsEqualTo(Three);
        var limited = await snapshot.QuerySql($"SELECT unnest({input}, max_depth := 2)", CancellationToken.None).SingleAsync();
        await Assert.That(limited[A]).IsEqualTo(1);
        await Assert.That(limited[B]).IsEqualTo(Two);
        var inner = (IReadOnlyDictionary<string, object?>)limited["inner"]!;
        await Assert.That(inner["c"]).IsEqualTo(Three);
    }

    /// <summary>Describes expanded fields even when the query has no rows.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DescribeEmptyResult()
    {
        const string sql = "DESCRIBE SELECT unnest(struct_pack(a := n, b := 'test')) FROM (VALUES (1)) t(n) WHERE n < 0";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(Two);
        await Assert.That(rows[0][ColumnName]).IsEqualTo(A);
        await Assert.That(rows[1][ColumnName]).IsEqualTo(B);
    }

    /// <summary>Preserves nested field names across a materialized common table expression.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DerivedFields()
    {
        const string source = "WITH data AS MATERIALIZED (SELECT struct_pack(x := 1, y := struct_pack(z := 2)) AS item, 3 AS val) ";
        var db = new Database();
        var token = CancellationToken.None;
        var nested = await db.Current.QuerySql($"{source}SELECT item.*, val FROM data", token).SingleAsync(token);
        await Assert.That(nested["x"]).IsEqualTo(1);
        await Assert.That(((IReadOnlyDictionary<string, object?>)nested["y"]!)["z"]).IsEqualTo(Two);
        var expanded = await db.Current.QuerySql($"{source}SELECT unnest(data.item, recursive := true), val FROM data", token).SingleAsync(token);
        await Assert.That(expanded["z"]).IsEqualTo(Two);
        await Assert.That(expanded["val"]).IsEqualTo(Three);
    }

    /// <summary>Combines struct fields with a list expansion.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Mixed()
    {
        const string sql = "SELECT unnest(struct_pack(a := 1, b := 2)), unnest([3,4]) AS item";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(Two);
        await Assert.That(rows[0]["a"]).IsEqualTo(1);
        await Assert.That(rows[1]["b"]).IsEqualTo(Two);
        await Assert.That(rows[1]["item"]).IsEqualTo(Four);
    }

    /// <summary>Rejects duplicate fields and malformed struct expansion.</summary>
    /// <param name="sql">Invalid statement.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SELECT unnest(struct_pack(a := 1, A := 2))")]
    [Arguments("SELECT unnest(struct_pack(a := 1,))")]
    [Arguments("SELECT unnest(struct_pack(a = 1))")]
    [Arguments("SELECT unnest(struct_pack(a := 1), recursive := true, max_depth := 2)")]
    public async Task RejectsInvalidInput(string sql) =>
        await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
}
