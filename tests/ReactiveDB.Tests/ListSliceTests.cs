// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections;

namespace ReactiveDB.Tests;

/// <summary>Checks list slicing and sequence expressions.</summary>
public sealed class ListSliceTests
{
    /// <summary>Projected column.</summary>
    private const string ValueColumn = "value";

    /// <summary>Checks inclusive slicing and exclusive ranges.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task SlicesAndSequences()
    {
        foreach (var expression in new[]
        {
            "list_slice([1,2,3],-1,1,-1)",
            "array_slice([1,2,3],3,1,-1)",
            "range(3,0,-1)",
            "generate_series(3,1,-1)",
        })
        {
            var rows = await new Database().Current.QuerySql($"SELECT {expression} AS value", CancellationToken.None).ToArrayAsync();
            var value = (IList)rows[0][ValueColumn]!;
            const int three = 3;
            await Assert.That(value.Count).IsEqualTo(three);
            await Assert.That(Convert.ToInt64(value[0], System.Globalization.CultureInfo.InvariantCulture)).IsEqualTo((long)three);
            await Assert.That(value.IsReadOnly).IsTrue();
        }
    }

    /// <summary>Exercises direction, nulls, bounds and invalid arity.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Boundaries()
    {
        foreach (var expression in new[]
        {
            "list_slice([1,2],99,100)",
            "list_slice([1,2],2,0,-1)",
            "range(0)",
            "range(3,1)",
            "range(1,3,-1)",
            "list_slice([],1,2)",
            "list_slice([1,2],2,1)",
            "list_slice([1,2],1,2,-1)",
            "list_slice([1,2],0,0)",
            "range(9223372036854775807,9223372036854775807)",
            "generate_series(9223372036854775807,9223372036854775807,1)",
            "generate_series(-9223372036854775808,-9223372036854775808,-1)",
            "list_slice([1,2],-99,99)",
            "range(2)",
            "range(0,2)",
            "list_slice([1,2],1,2)",
        })
        {
            var rows = await new Database().Current.QuerySql($"SELECT {expression} AS value", CancellationToken.None).ToArrayAsync();
            await Assert.That(((IList)rows[0][ValueColumn]!).IsReadOnly).IsTrue();
        }

        foreach (var expression in new[]
        {
            "range(NULL)",
            "list_slice(NULL,1,2)",
            "list_slice([1],NULL,1)",
            "generate_series(1,NULL)",
        })
        {
            var rows = await new Database().Current.QuerySql($"SELECT {expression} AS value", CancellationToken.None).ToArrayAsync();
            await Assert.That(rows[0][ValueColumn]).IsNull();
        }

        foreach (var expression in new[]
        {
            "range()",
            "range(1,2,3,4)",
            "list_slice([])",
            "list_slice([],1,2,3,4)",
            "range(-9223372036854775808,9223372036854775807)",
            "range(0,1,0)",
            "list_slice([1],1,1,0)",
        })
        {
            await Assert.That(async () => await new Database().Current.QuerySql($"SELECT {expression}", CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
        }
    }

    /// <summary>Checks clamping results and sequence lengths.</summary>
    /// <param name="expression">Expression.</param>
    /// <param name="expected">Length.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("list_slice([1,2],99,100)", 0)]
    [Arguments("list_slice([1,2],2,0,-1)", 2)]
    [Arguments("list_slice([1,2],-99,99)", 2)]
    [Arguments("list_slice([1,2],0,2,-1)", 0)]
    [Arguments("range(0,5,2)", 3)]
    [Arguments("generate_series(0,5,2)", 3)]
    [Arguments("generate_series(0,4,2)", 3)]
    public async Task Lengths(string expression, int expected)
    {
        var rows = await new Database().Current.QuerySql($"SELECT {expression} AS value", CancellationToken.None).ToArrayAsync();
        await Assert.That(((IList)rows[0][ValueColumn]!).Count).IsEqualTo(expected);
    }
}
