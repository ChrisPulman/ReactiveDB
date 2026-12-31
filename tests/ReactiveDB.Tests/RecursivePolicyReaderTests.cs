// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.RegularExpressions;
using Row = System.Collections.Generic.IReadOnlyDictionary<string, object?>;

namespace ReactiveDB.Tests;

/// <summary>Checks that concurrent readers own separate recursive working tables.</summary>
public sealed class RecursivePolicyReaderTests
{
    /// <summary>Starts two readers before releasing either anchor.</summary>
    /// <param name="keyed">Whether to maintain a recursive key index.</param>
    /// <param name="token">Test cancellation.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    [Timeout(TestHangGuard.Milliseconds)]
    public async Task OverlappingReaders(bool keyed, CancellationToken token)
    {
        const int readers = 2;
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var inputs = new List<IAsyncEnumerable<Row>>();
        var origin = new SqlOrigin(null, Match.Empty) { Policies = [new(SqlCollation.Parse("nocase"))] };
        var seed = new SqlResult(["k"], Anchor(), origin);
        var result = keyed
            ? SqlKeyedRecursion.Bind(seed, "k", false, false, (rows, _) => Bind(rows), token)
            : SqlRecursion.Bind(seed, false, Bind, token);
        var left = result.Rows.ToArrayAsync(token);
        var right = result.Rows.ToArrayAsync(token);
        release.SetResult();
        await Assert.That((await left).Length).IsEqualTo(1);
        await Assert.That((await right).Length).IsEqualTo(1);
        await Assert.That(inputs.Count).IsEqualTo(readers);
        await Assert.That(ReferenceEquals(inputs[0], inputs[1])).IsFalse();

        SqlResult Bind(SqlResult working)
        {
            inputs.Add(working.Rows);
            return working;
        }

        async IAsyncEnumerable<Row> Anchor()
        {
            await release.Task.WaitAsync(token);
            yield return new Dictionary<string, object?> { ["k"] = "K" };
        }
    }
}
