// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks struct reconciliation across SQL set operands.</summary>
public sealed class StructSetTests
{
    /// <summary>Number of rows or fields in a pair.</summary>
    private const int Pair = 2;

    /// <summary>Right operand's unconverted value.</summary>
    private const int RightValue = 3;

    /// <summary>Right operand's promoted value.</summary>
    private const long Promoted = 4L;

    /// <summary>Struct column name.</summary>
    private const string Item = "item";

    /// <summary>Preserves left field names and order and pads absent fields.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task UnionAllFields()
    {
        const string sql = "SELECT struct_pack(First := 1, shared := 2) AS item UNION ALL SELECT struct_pack(SHARED := 3, last := 4)";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(Pair);
        var left = (IReadOnlyDictionary<string, object?>)rows[0][Item]!;
        var right = (IReadOnlyDictionary<string, object?>)rows[1][Item]!;
        await Assert.That(string.Join(",", left.Keys)).IsEqualTo("First,shared,last");
        await Assert.That(string.Join(",", right.Keys)).IsEqualTo("First,shared,last");
        await Assert.That(left["last"]).IsNull();
        await Assert.That(right["First"]).IsNull();
        await Assert.That(right["shared"]).IsEqualTo(RightValue);
    }

    /// <summary>Compares reconciled fields by name, including null padding.</summary>
    /// <param name="operation">Set operator.</param>
    /// <param name="count">Expected row count.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("UNION", 1)]
    [Arguments("INTERSECT", 1)]
    [Arguments("EXCEPT", 0)]
    public async Task Compares(string operation, int count)
    {
        var sql = $"SELECT struct_pack(a := 1, b := NULL) AS item {operation} SELECT struct_pack(A := 1)";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(count);
    }

    /// <summary>Reorders matching fields and promotes their numeric values.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task ReordersAndPromotes()
    {
        const string sql = "SELECT unnest(item) FROM (SELECT struct_pack(a := 1, b := 2) AS item UNION ALL SELECT struct_pack(B := 3, A := CAST(4 AS BIGINT))) t";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows[0]["a"]).IsEqualTo(1L);
        await Assert.That(rows[1]["a"]).IsEqualTo(Promoted);
        await Assert.That(rows[1]["b"]).IsEqualTo(RightValue);
    }

    /// <summary>Reconciles fields recursively within nested structs.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task NestedFields()
    {
        const string sql = "SELECT struct_pack(child := struct_pack(a := 1)) AS item UNION ALL SELECT struct_pack(child := struct_pack(b := 2))";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        var left = (IReadOnlyDictionary<string, object?>)rows[0][Item]!;
        var child = (IReadOnlyDictionary<string, object?>)left["child"]!;
        await Assert.That(string.Join(",", child.Keys)).IsEqualTo("a,b");
        await Assert.That(child["a"]).IsEqualTo(1);
        await Assert.That(child["b"]).IsNull();
    }

    /// <summary>Checks direct, reordered and materialized projections through the same output labels.</summary>
    /// <param name="source">Left projection.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("SELECT struct_pack(a := 1) AS item")]
    [Arguments("SELECT item FROM (SELECT struct_pack(a := 1) AS item) t")]
    public async Task SharedLabels(string source)
    {
        var sql = $"{source} UNION ALL SELECT struct_pack(b := 2, a := CAST(1 AS BIGINT)) AS item";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        var left = (IReadOnlyDictionary<string, object?>)rows[0][Item]!;
        var right = (IReadOnlyDictionary<string, object?>)rows[1][Item]!;
        await Assert.That(left["a"]).IsEqualTo(1L);
        await Assert.That(left["b"]).IsNull();
        await Assert.That(right["b"]).IsEqualTo(Pair);
    }

    /// <summary>Converts a nested collection of records before comparison.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task ListsOfStructs()
    {
        const string sql = "SELECT [struct_pack(a := 1),NULL] AS entries UNION SELECT [struct_pack(A := '1', b := NULL),NULL]";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        var entries = (System.Collections.IList)row["entries"]!;
        var record = (IReadOnlyDictionary<string, object?>)entries[0]!;
        await Assert.That(record["a"]).IsEqualTo("1");
        await Assert.That(record["b"]).IsNull();
        await Assert.That(entries[1]).IsNull();
    }

    /// <summary>Preserves aligned fields through table creation and checkpoint recovery.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task Recovery()
    {
        var directory = Directory.CreateTempSubdirectory();
        var path = Path.Combine(directory.FullName, "records.dbrx");
        var token = CancellationToken.None;
        try
        {
            await using (var db = await DatabaseFile.OpenAsync(path, new(), token))
            {
                const string create = "CREATE TABLE records AS SELECT struct_pack(child := struct_pack(x := 1)) AS data UNION ALL SELECT struct_pack(child := struct_pack(y := 'second'))";
                _ = await db.ExecuteSqlAsync(create, token);
                await db.CheckpointAsync(token);
            }

            await using var restored = await DatabaseFile.OpenAsync(path, new(), token);
            const string query = "SELECT data.child.x AS x, data.child.y AS y FROM records ORDER BY x NULLS LAST";
            var rows = await restored.Current.QuerySql(query, token).ToArrayAsync(token);
            await Assert.That(rows[0]["x"]).IsEqualTo(1);
            await Assert.That(rows[0]["y"]).IsNull();
            await Assert.That(rows[1]["x"]).IsNull();
            await Assert.That(rows[1]["y"]).IsEqualTo("second");
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    /// <summary>Retains reconciled schema even when either operand is empty.</summary>
    /// <param name="leftPredicate">Left filter.</param>
    /// <param name="rightPredicate">Right filter.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("FALSE", "TRUE")]
    [Arguments("TRUE", "FALSE")]
    [Arguments("FALSE", "FALSE")]
    public async Task EmptyOperandSchema(string leftPredicate, string rightPredicate)
    {
        var sql = $"DESCRIBE SELECT unnest(item) FROM (SELECT struct_pack(a := 1) AS item WHERE {leftPredicate} UNION ALL SELECT struct_pack(b := CAST(2 AS BIGINT)) WHERE {rightPredicate}) t";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(Pair);
        await Assert.That(rows[0]["column_name"]).IsEqualTo("a");
        await Assert.That(rows[0]["column_type"]).IsEqualTo("INTEGER");
        await Assert.That(rows[1]["column_name"]).IsEqualTo("b");
        await Assert.That(rows[1]["column_type"]).IsEqualTo("BIGINT");
    }
}
