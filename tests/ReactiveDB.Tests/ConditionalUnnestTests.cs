// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks direct conditional UNNEST operands.</summary>
public sealed class ConditionalUnnestTests
{
    /// <summary>Expands IF, CASE and COALESCE struct branches by name.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task StructBranches()
    {
        const int two = 2;
        await GroupingAssertions.CheckAsync(
            "SELECT unnest(IF(true,struct_pack(a := 1),struct_pack(b := 2)))",
            [[1, null]]);
        await GroupingAssertions.CheckAsync(
            "SELECT unnest(CASE WHEN false THEN struct_pack(a := 1) ELSE struct_pack(b := 2) END)",
            [[null, two]]);
        await GroupingAssertions.CheckAsync(
            "SELECT unnest(COALESCE(NULL,struct_pack(a := 1,b := 2)))",
            [[1, two]]);
        await GroupingAssertions.CheckAsync(
            "SELECT unnest(IF(false,struct_pack(a := 1),NULL))",
            [[null]]);
        await GroupingAssertions.CheckAsync(
            "SELECT unnest(CASE WHEN false THEN struct_pack(a := 1) END)",
            [[null]]);
    }

    /// <summary>Expands nested conditional structs recursively with scalar outputs.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task NestedAndScalar()
    {
        const int two = 2;
        await GroupingAssertions.CheckAsync(
            "SELECT 1 AS first, unnest(IF(true,struct_pack(child := struct_pack(a := 1,b := 2)),NULL), recursive := true), 1 AS last",
            [[1, 1, two, 1]]);
        await GroupingAssertions.CheckAsync(
            "SELECT unnest(COALESCE(NULL,struct_pack(child := struct_pack(a := 1,b := NULL))), max_depth := 2)",
            [[1, null]]);
        await GroupingAssertions.CheckAsync(
            "SELECT unnest(CASE WHEN true THEN struct_pack(child := struct_pack(a := 1)) ELSE struct_pack(child := struct_pack(b := 2)) END, recursive := true)",
            [[1, null]]);
    }

    /// <summary>Separates multiple selectors and reads fields alongside a list expansion.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task IndependentChoices()
    {
        const int two = 2;
        const int three = 3;
        await GroupingAssertions.CheckAsync(
            "SELECT child['a'] AS a, item FROM (SELECT unnest(IF(true,struct_pack(child := struct_pack(a := 1)),NULL)), "
            + "unnest([2,3]) AS item) q",
            [[1, two], [1, three]]);
        await GroupingAssertions.CheckAsync(
            "SELECT v.a FROM (SELECT struct_concat(IF(true,struct_pack(a := 1),NULL),struct_pack(b := 2)) AS v) d",
            [[1]]);
        await GroupingAssertions.CheckAsync(
            "SELECT unnest(IF(true,struct_pack(a := 1,b := 2),NULL)), unnest(COALESCE(NULL,struct_pack(c := 3)))",
            [[1, two, three]]);
        await GroupingAssertions.CheckAsync(
            "SELECT unnest(IF(true,struct_pack(a := 1),NULL)), unnest([2,3]) AS item",
            [[1, two], [1, three]]);
        await GroupingAssertions.CheckAsync(
            "SELECT unnest(c) FROM (SELECT unnest(IF(true,struct_pack(c := struct_pack(a := 1)),NULL))) q",
            [[1]]);
    }

    /// <summary>Shares a branch selection across sibling fields and repeated list rows.</summary>
    /// <param name="withList">Include two list elements per input.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task OncePerInput(bool withList)
    {
        const int two = 2;
        var reads = 0;
        int[] inputs = [1, two];
        var columns = new Dictionary<string, Func<int, object?>> { ["flag"] = ReadFlag };
        var extra = withList ? ", unnest([1,2]) AS item" : string.Empty;
        var sql = $"SELECT unnest(IF(flag,struct_pack(a := 1,b := 2),NULL)){extra} FROM rows";
        var rows = await inputs.ToAsyncEnumerable().QuerySql(sql, columns).ToArrayAsync();
        await Assert.That(reads).IsEqualTo(inputs.Length);
        await Assert.That(rows.Length).IsEqualTo(withList ? inputs.Length * two : inputs.Length);
        await Assert.That(rows[0]["b"]).IsEqualTo(two);
        await Assert.That(rows[^1]["a"]).IsNull();

        object ReadFlag(int input)
        {
            reads++;
            return input == 1;
        }
    }

    /// <summary>Keeps conditional lists on the ordinary list expansion path.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Lists()
    {
        const int two = 2;
        await GroupingAssertions.CheckAsync("SELECT 1 AS tag, unnest(IF(true,[1,2],[])) AS v", [[1, 1], [1, two]]);
        await GroupingAssertions.CheckAsync("SELECT unnest(COALESCE(NULL,[1,2])) AS v", [[1], [two]]);
        await GroupingAssertions.CheckAsync("SELECT unnest(CASE WHEN false THEN [1] ELSE [] END) AS v", []);
        await GroupingAssertions.CheckAsync("SELECT unnest(IF(false,[1],NULL)) AS v", []);
    }
}
