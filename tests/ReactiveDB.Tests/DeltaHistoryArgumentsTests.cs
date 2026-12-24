// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks eager Delta history argument validation and cancellation.</summary>
public sealed class DeltaHistoryArgumentsTests
{
    /// <summary>Modes for commit summaries and individual actions.</summary>
    private static readonly bool[] Modes = [false, true];

    /// <summary>Invalid inclusive version ranges.</summary>
    private static readonly (long First, long Last)[] InvalidRanges = [(-1, 0), (0, -1), (2, 1), (long.MinValue, long.MaxValue)];

    /// <summary>Both overloads reject null resolvers synchronously for both history forms.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NullResolver_ThrowsBeforeEnumeration()
    {
        foreach (var actions in Modes)
        {
            foreach (var limit in Modes)
            {
                await Assert.That(() => Create(actions, limit, 0, 0, null!, 1)).Throws<ArgumentNullException>();
            }
        }
    }

    /// <summary>Negative and reversed version bounds fail before a resolver can be invoked.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task InvalidRanges_ThrowBeforeEnumeration()
    {
        foreach (var actions in Modes)
        {
            foreach (var limit in Modes)
            {
                foreach (var range in InvalidRanges)
                {
                    await Assert.That(() => Create(actions, limit, range.First, range.Last, NeverOpen, 1)).Throws<ArgumentOutOfRangeException>();
                }
            }
        }
    }

    /// <summary>Explicit maximum line bytes must be positive.</summary>
    /// <param name="limit">Invalid byte limit.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(-1)]
    [Arguments(int.MinValue)]
    public async Task InvalidLineLimit_ThrowsBeforeEnumeration(int limit)
    {
        foreach (var actions in Modes)
        {
            await Assert.That(() => Create(actions, true, 0, 0, NeverOpen, limit)).Throws<ArgumentOutOfRangeException>();
        }
    }

    /// <summary>Operation and enumeration cancellation each prevent any resolver call.</summary>
    /// <param name="actions">Whether to enumerate actions instead of commits.</param>
    /// <param name="operation">Whether the canceled token belongs to the operation.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false, false)]
    [Arguments(false, true)]
    [Arguments(true, false)]
    [Arguments(true, true)]
    public async Task PreCanceledEnumeration_DoesNotOpenLog(bool actions, bool operation)
    {
        var called = false;
        ValueTask<Stream> Resolve(string path, CancellationToken token)
        {
            called = true;
            ArgumentException.ThrowIfNullOrEmpty(path);
            token.ThrowIfCancellationRequested();
            return ValueTask.FromResult<Stream>(new MemoryStream());
        }

        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();
        var operationToken = operation ? cancellation.Token : CancellationToken.None;
        var enumerationToken = operation ? CancellationToken.None : cancellation.Token;
        if (actions)
        {
            await AssertCanceledAsync(DeltaLakeHistory.ReadActionsAsync(0, 0, Resolve, operationToken), enumerationToken);
        }
        else
        {
            await AssertCanceledAsync(DeltaLakeHistory.ReadAsync(0, 0, Resolve, operationToken), enumerationToken);
        }

        await Assert.That(called).IsFalse();
    }

    /// <summary>Constructs either API and overload without starting enumeration.</summary>
    /// <param name="actions">Whether to use the action reader.</param>
    /// <param name="limit">Whether to supply a byte limit.</param>
    /// <param name="first">First version.</param>
    /// <param name="last">Last version.</param>
    /// <param name="resolver">Log stream resolver.</param>
    /// <param name="maximum">Maximum line size.</param>
    /// <returns>Deferred sequence boxed for shared argument checks.</returns>
    private static object Create(bool actions, bool limit, long first, long last, Func<string, CancellationToken, ValueTask<Stream>> resolver, int maximum)
    {
        if (actions)
        {
            return limit
                ? DeltaLakeHistory.ReadActionsAsync(first, last, resolver, maximum, CancellationToken.None)
                : DeltaLakeHistory.ReadActionsAsync(first, last, resolver, CancellationToken.None);
        }

        return limit
            ? DeltaLakeHistory.ReadAsync(first, last, resolver, maximum, CancellationToken.None)
            : DeltaLakeHistory.ReadAsync(first, last, resolver, CancellationToken.None);
    }

    /// <summary>Fails if validation unexpectedly opens a source stream.</summary>
    /// <param name="path">Requested path.</param>
    /// <param name="token">Cancellation token.</param>
    /// <returns>No stream.</returns>
    /// <exception cref="InvalidOperationException">The resolver was unexpectedly invoked.</exception>
    private static ValueTask<Stream> NeverOpen(string path, CancellationToken token) => throw new InvalidOperationException("Unexpected resolver call.");

    /// <summary>Confirms cancellation occurs on the first move without opening a stream.</summary>
    /// <typeparam name="T">History element type.</typeparam>
    /// <param name="source">History stream.</param>
    /// <param name="token">Enumerator cancellation token.</param>
    /// <returns>Test completion.</returns>
    private static async Task AssertCanceledAsync<T>(IAsyncEnumerable<T> source, CancellationToken token)
    {
        await using var cursor = source.GetAsyncEnumerator(token);
        await Assert.That(async () => await cursor.MoveNextAsync()).Throws<OperationCanceledException>();
    }
}
