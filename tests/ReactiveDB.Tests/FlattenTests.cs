// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections;

namespace ReactiveDB.Tests;

/// <summary>Checks one-level flattening through SQL queries.</summary>
public sealed class FlattenTests
{
    /// <summary>Result column name.</summary>
    private const string Value = "value";

    /// <summary>Expected second value.</summary>
    private const long Two = 2L;

    /// <summary>Expected third value.</summary>
    private const long Three = 3L;

    /// <summary>Expected fourth value.</summary>
    private const long Four = 4L;

    /// <summary>Expected inner list length.</summary>
    private const int Pair = 2;

    /// <summary>Concatenates inner lists in order and preserves null elements.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task PreservesOrderAndNullElements()
    {
        const string sql = "SELECT flatten([[1,2],NULL,[],[NULL,3]]) AS value";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        var value = (IList)rows[0][Value]!;
        const int expectedCount = 4;
        await Assert.That(value.Count).IsEqualTo(expectedCount);
        await Assert.That(Convert.ToInt64(value[0], System.Globalization.CultureInfo.InvariantCulture)).IsEqualTo(1L);
        await Assert.That(Convert.ToInt64(value[1], System.Globalization.CultureInfo.InvariantCulture)).IsEqualTo(Two);
        await Assert.That(value[2]).IsNull();
        await Assert.That(Convert.ToInt64(value[3], System.Globalization.CultureInfo.InvariantCulture)).IsEqualTo(Three);
        await Assert.That(value.IsReadOnly).IsTrue();
    }

    /// <summary>Preserves nested lists after removing exactly one level.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RemovesExactlyOneLevel()
    {
        const string sql = "SELECT flatten([[[1],[2,3]],[[4]]]) AS value";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        var value = (IList)rows[0][Value]!;
        const int expectedCount = 3;
        await Assert.That(value.Count).IsEqualTo(expectedCount);
        await Assert.That(((IList)value[0]!).Count).IsEqualTo(1);
        await Assert.That(((IList)value[1]!).Count).IsEqualTo(Pair);
        await Assert.That(Convert.ToInt64(((IList)value[2]!)[0], System.Globalization.CultureInfo.InvariantCulture)).IsEqualTo(Four);
    }

    /// <summary>Distinguishes a null operand from empty and null inner lists.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NullAndEmptyLists()
    {
        const string sql = "SELECT flatten(NULL), list_count(flatten([])), list_count(flatten([[],[]])), "
            + "list_count(flatten([NULL])), list_count(flatten([[NULL]]))";
        await GroupingAssertions.CheckAsync(sql, [[null, 0, 0, 0, 0]]);
        var rows = await new Database().Current.QuerySql("SELECT flatten([[NULL]]) AS value", CancellationToken.None).ToArrayAsync();
        var value = (IList)rows[0][Value]!;
        await Assert.That(value.Count).IsEqualTo(1);
        await Assert.That(value[0]).IsNull();
    }

    /// <summary>Rejects scalar operands, scalar inner entries and invalid arity.</summary>
    /// <param name="expression">Invalid expression.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("flatten(1)")]
    [Arguments("flatten([1,2])")]
    [Arguments("flatten([[1],2])")]
    [Arguments("flatten()")]
    [Arguments("flatten([],[])")]
    public async Task InvalidShape(string expression) =>
        await Assert.That(async () => await new Database().Current.QuerySql($"SELECT {expression}", CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
}
