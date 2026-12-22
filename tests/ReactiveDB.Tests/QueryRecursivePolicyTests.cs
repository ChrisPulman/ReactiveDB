// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.RegularExpressions;

namespace ReactiveDB.Tests;

/// <summary>Checks recursive policy initialization and positional inheritance.</summary>
public sealed class QueryRecursivePolicyTests
{
    /// <summary>Leaves an anchor with no metadata unannotated while retaining its rows.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Anchor_WithoutOrigin_PreservesRowsAndHasNoOrigin()
    {
        var rows = Array.Empty<IReadOnlyDictionary<string, object?>>().ToAsyncEnumerable();
        var seed = new SqlResult(["value"], rows);
        var result = SqlRecursivePolicy.Anchor(seed);
        await Assert.That(result.Origin).IsNull();
        await Assert.That(result.Rows).IsSameReferenceAs(rows);
        await Assert.That(result.Names).IsSameReferenceAs(seed.Names);
    }

    /// <summary>Adds a new positional policy without changing an existing policy or its original array.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Merge_ExistingPolicyArray_AddsIndependentOrdinal()
    {
        var first = SqlCollation.Binary;
        var second = SqlCollation.Parse("nocase");
        SqlCollation?[] original = [first, null];
        var rows = Array.Empty<IReadOnlyDictionary<string, object?>>().ToAsyncEnumerable();
        var seed = new SqlResult(["a", "b"], rows, new SqlOrigin(null, Match.Empty) { Collations = original });
        var step = new SqlResult(["a", "b"], rows, new SqlOrigin(null, Match.Empty) { Collations = [null, second] });

        await Assert.That(SqlRecursivePolicy.Merge(ref seed, step)).IsTrue();
        await Assert.That(seed.Origin!.Collations![0]).IsSameReferenceAs(first);
        await Assert.That(seed.Origin.Collations[1]).IsSameReferenceAs(second);
        await Assert.That(original[0]).IsSameReferenceAs(first);
        await Assert.That(original[1]).IsNull();
        await Assert.That(SqlRecursivePolicy.Merge(ref seed, step)).IsFalse();
    }
}
