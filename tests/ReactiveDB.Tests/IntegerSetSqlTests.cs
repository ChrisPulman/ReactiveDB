// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Row = System.Collections.Generic.IReadOnlyDictionary<string, object?>;

namespace ReactiveDB.Tests;

/// <summary>Checks SQL dispatch to stable integer set operations.</summary>
public sealed class IntegerSetSqlTests
{
    /// <summary>The projected column name.</summary>
    private const string ValueName = "value";

    /// <summary>A repeated value shared by both operands.</summary>
    private const int SharedValue = 2;

    /// <summary>A distinct left-only value.</summary>
    private const int LeftValue = 3;

    /// <summary>A distinct right-only value.</summary>
    private const int RightValue = 4;

    /// <summary>Resolves mixed-case SQL prefixes with the requested multiplicity.</summary>
    /// <param name="operation">The SQL operation prefix.</param>
    /// <param name="all">Whether duplicates are retained.</param>
    /// <param name="expected">The resolved operation.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments("uNiOn", false, "Union")]
    [Arguments("uNiOn", true, "UnionAll")]
    [Arguments("iNtErSeCt", false, "Intersect")]
    [Arguments("iNtErSeCt", true, "IntersectAll")]
    [Arguments("eXcEpT", false, "Except")]
    [Arguments("eXcEpT", true, "ExceptAll")]
    public async Task ResolvesSqlOperation(string operation, bool all, string expected) =>
        await Assert.That(SqlIntegerSet.Resolve(operation, all).ToString()).IsEqualTo(expected);

    /// <summary>Rejects SQL operation names without a supported prefix.</summary>
    /// <param name="all">Whether duplicates would be retained.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task RejectsUnknownOperation(bool all) =>
        await Assert.That(() => SqlIntegerSet.Resolve("UNKNOWN", all)).Throws<FormatException>();

    /// <summary>Preserves operand order while applying integer and null multiplicities.</summary>
    /// <param name="operation">The SQL operation prefix.</param>
    /// <param name="all">Whether duplicates are retained.</param>
    /// <param name="expected">The expected ordered values.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments("UNION", false, "2,null,1,3,4")]
    [Arguments("UNION", true, "2,null,1,2,null,3,2,null,2,2,4,null,null")]
    [Arguments("INTERSECT", false, "2,null")]
    [Arguments("INTERSECT", true, "2,null,2,null")]
    [Arguments("EXCEPT", false, "1,3")]
    [Arguments("EXCEPT", true, "1,3,2")]
    public async Task DispatchesStableIntegerRows(string operation, bool all, string expected)
    {
        var left = Rows(SharedValue, null, 1, SharedValue, null, LeftValue, SharedValue);
        var right = Rows(null, SharedValue, SharedValue, RightValue, null, null);
        var rows = await SqlIntegerSet.Execute(
            left,
            right,
            [ValueName],
            SqlIntegerSet.Resolve(operation, all),
            EqualityComparer<Row>.Default,
            CancellationToken.None).ToArrayAsync();
        var values = new List<string>();
        foreach (var row in rows)
        {
            values.Add(row[ValueName]?.ToString() ?? "null");
            await Assert.That(row.Count).IsEqualTo(1);
            await Assert.That(row.ContainsKey(ValueName)).IsTrue();
        }

        var actual = string.Join(",", values);

        await Assert.That(actual).IsEqualTo(expected);
    }

    /// <summary>Finishes a query with two independently cancellable tokens.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task LinkedTokens()
    {
        using var first = new CancellationTokenSource();
        using var second = new CancellationTokenSource();
        var query = SqlIntegerSet.Execute(Rows(1), Rows(1), [ValueName], IntegerSetOperation.Intersect, EqualityComparer<Row>.Default, first.Token);
        var count = 0;
        await foreach (var row in query.WithCancellation(second.Token))
        {
            await Assert.That(row[ValueName]).IsEqualTo(1);
            count++;
        }

        await Assert.That(count).IsEqualTo(1);
    }

    /// <summary>Produces independently allocated rows containing integer or null values.</summary>
    /// <param name="values">The operand values.</param>
    /// <returns>The asynchronous operand rows.</returns>
    private static async IAsyncEnumerable<Row> Rows(params int?[] values)
    {
        await Task.CompletedTask;
        foreach (var value in values)
        {
            yield return new Dictionary<string, object?> { [ValueName] = value };
        }
    }
}
