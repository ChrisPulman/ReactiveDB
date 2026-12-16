// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks constructed SQL struct expressions.</summary>
public sealed class StructValueTests
{
    /// <summary>Checks nesting, read-only fields and named access.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Constructs()
    {
        const string sql = "SELECT struct_pack(Name := 'Ada', nested := struct_pack(x := [1,NULL]), missing := NULL) AS item";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        var value = (IReadOnlyDictionary<string, object?>)rows[0]["item"]!;
        await Assert.That(value["NAME"]).IsEqualTo("Ada");
        await Assert.That(value["missing"]).IsNull();
        var nested = (IReadOnlyDictionary<string, object?>)value["nested"]!;
        await Assert.That(((System.Collections.IList)nested["x"]!)[1]).IsNull();
        await Assert.That(((IDictionary<string, object?>)value).IsReadOnly).IsTrue();
        await Assert.That(() => ((IDictionary<string, object?>)value).Add("other", 1)).Throws<NotSupportedException>();
    }

    /// <summary>Checks access by name and position through nested expressions.</summary>
    /// <param name="expression">Expression.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("struct_extract(struct_pack(a := 1), 'A')")]
    [Arguments("struct_extract_at(struct_pack(a := 0,b := 1),2)")]
    [Arguments("struct_extract_at(struct_pack(a := 1),1)")]
    [Arguments("struct_pack(a := 1)['a']")]
    [Arguments("struct_pack(a := struct_pack(b := 1))['A']['B']")]
    [Arguments("[struct_pack(a := 1)][1]['a']")]
    [Arguments("struct_extract(struct_pack(a := 0,b := 1), 'b')")]
    public async Task Extracts(string expression)
    {
        var rows = await new Database().Current.QuerySql($"SELECT {expression} AS result", CancellationToken.None).ToArrayAsync();
        await Assert.That(rows[0]["result"]).IsEqualTo(1);
    }

    /// <summary>Checks filtering and derived projection with row-dependent values.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Filters()
    {
        const string sql = "SELECT struct_extract(item,'n') + 1 AS answer FROM "
            + "(SELECT struct_pack(n := n, flag := n > 1) AS item FROM (VALUES (1),(2)) t(n)) q "
            + "WHERE struct_extract(item,'flag')";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(1);
        const int three = 3;
        await Assert.That(rows[0]["answer"]).IsEqualTo(three);
    }

    /// <summary>Checks null extraction operands and fields.</summary>
    /// <param name="expression">Expression.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("struct_extract(NULL,'a')")]
    [Arguments("struct_extract(struct_pack(a := 1),NULL)")]
    [Arguments("struct_extract_at(NULL,1)")]
    [Arguments("struct_extract_at(struct_pack(a := 1),NULL)")]
    [Arguments("struct_extract_at(struct_pack(a := NULL),1)")]
    [Arguments("struct_pack(a := NULL)['a']")]
    public async Task Nulls(string expression)
    {
        var rows = await new Database().Current.QuerySql($"SELECT {expression} AS absent", CancellationToken.None).ToArrayAsync();
        await Assert.That(rows[0]["absent"]).IsNull();
    }

    /// <summary>Rejects invalid fields, operands, arities and positions.</summary>
    /// <param name="expression">Expression.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("struct_pack()")]
    [Arguments("struct_pack(a := 1,A := 2)")]
    [Arguments("struct_pack(a = 1)")]
    [Arguments("struct_pack(a : 1)")]
    [Arguments("struct_pack(1 := 1)")]
    [Arguments("struct_pack(a.b := 1)")]
    [Arguments("struct_pack(a := 1,)")]
    [Arguments("struct_extract(struct_pack(a := 1),'missing')")]
    [Arguments("struct_extract(struct_pack(a := 1),1)")]
    [Arguments("struct_extract(1,'a')")]
    [Arguments("struct_extract_at(1,1)")]
    [Arguments("struct_extract_at(struct_pack(a := 1),0)")]
    [Arguments("struct_extract_at(struct_pack(a := 1),-1)")]
    [Arguments("struct_extract_at(struct_pack(a := 1),2)")]
    [Arguments("struct_extract(struct_pack(a := 1))")]
    [Arguments("struct_extract_at(struct_pack(a := 1),1,2)")]
    public async Task Rejects(string expression) =>
        await Assert.That(async () => await new Database().Current.QuerySql($"SELECT {expression}", CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
}
