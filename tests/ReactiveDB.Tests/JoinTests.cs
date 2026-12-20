// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using TUnit.Assertions;
using TUnit.Core;

namespace ReactiveDB.Tests;

/// <summary>Checks SQL hash joins.</summary>
public class JoinTests
{
    /// <summary>Reports the public parameter rather than the delegated tuple member for a null result selector.</summary>
    /// <returns>The verification task.</returns>
    [Test]
    public async Task RejectsNullResultSelectorByName()
    {
        Func<string?, string?, string> selector = null!;
        var exception = await Assert.That(() => Rows("a").InnerHashJoin(Rows("a"), static key => key!, static key => key!, selector, null, CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(exception!.ParamName).IsEqualTo("resultSelector");
    }

    /// <summary>Checks duplicate and null semantics.</summary>
    /// <returns>The verification task.</returns>
    [Test]
    public async Task JoinsDuplicatesAndSkipsNulls()
    {
        using var operation = new CancellationTokenSource();
        using var consumer = new CancellationTokenSource();
        var result = await Rows("a", "z", null).InnerHashJoin(
            Rows("A", "a", null),
            static x => x!,
            static x => x!,
            static (x, y) => x + y,
            StringComparer.OrdinalIgnoreCase,
            operation.Token).ToArrayAsync(consumer.Token);
        await Assert.That(result[0]).IsEqualTo("aA");
        await Assert.That(result[1]).IsEqualTo("aa");
        await Assert.That(await Rows("z").InnerHashJoin(Rows("x"), static x => x!, static x => x!, static (x, y) => x + y, null, CancellationToken.None).CountAsync()).IsEqualTo(0);
    }

    /// <summary>Combines a join with a multiset filter under distinct cancellation lifetimes.</summary>
    /// <returns>The verification task.</returns>
    [Test]
    public async Task CombinedQuery()
    {
        using var operation = new CancellationTokenSource();
        using var consumer = new CancellationTokenSource();
        var rows = Rows("a").InnerHashJoin(Rows("a"), static x => x!, static x => x!, static (x, y) => x + y, null, operation.Token);
        var result = await rows.ExceptAll(Rows("b"), null, operation.Token).ToArrayAsync(consumer.Token);
        await Assert.That(result[0]).IsEqualTo("aa");
    }

    /// <summary>Checks unmatched projections on both sides including SQL nulls.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task OuterRows()
    {
        var result = await Rows("a", "b", null).OuterHashJoin(
            Rows("a", "c", null),
            static x => x!,
            static x => x!,
            (static (x, y) => x + y, static x => $"L{x}", static y => $"R{y}"),
            StringComparer.Ordinal,
            CancellationToken.None).ToArrayAsync();
        await Assert.That(string.Join(",", result)).IsEqualTo("aa,Lb,L,R,Rc");
    }

    /// <summary>Expands matched and unmatched duplicate buckets in their original per-key order.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task PreservesBucketOrder()
    {
        var result = await Rows("a", "b", "a").OuterHashJoin(
            Rows("a1", "c1", "b1", "c2", "a2", "a3", "d1", "c3"),
            static x => x!,
            static x => x![..1],
            (static (x, y) => x + y, static x => $"L{x}", static y => $"R{y}"),
            StringComparer.Ordinal,
            CancellationToken.None).ToArrayAsync();
        await Assert.That(string.Join(",", result)).IsEqualTo("aa1,aa2,aa3,bb1,aa1,aa2,aa3,Rc1,Rc2,Rc3,Rd1");
    }

    /// <summary>Verifies existence filtering without duplicate expansion.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task Existence()
    {
        using var operation = new CancellationTokenSource();
        using var consumer = new CancellationTokenSource();
        var left = Rows("a", "b", null);
        var right = Rows("a", "a", null);
        var semi = left.SemiJoin(right, static x => x!, static x => x!, null, operation.Token);
        var anti = left.AntiJoin(right, static x => x!, static x => x!, null, CancellationToken.None);
        await Assert.That(await semi.SingleAsync(consumer.Token)).IsEqualTo("a");
        await Assert.That(string.Join(",", await anti.ToArrayAsync())).IsEqualTo("b,");
    }

    /// <summary>Creates rows.</summary>
    /// <param name="values">Values.</param>
    /// <returns>The rows.</returns>
    private static async IAsyncEnumerable<string?> Rows(params string?[] values)
    {
        await Task.CompletedTask;
        foreach (var value in values)
        {
            yield return value;
        }
    }
}
