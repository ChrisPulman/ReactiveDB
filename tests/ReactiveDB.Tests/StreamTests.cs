// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveUI.Primitives;
using ReactiveUI.Primitives.Async;
using TUnit.Assertions;
using TUnit.Core;

namespace ReactiveDB.Tests;

/// <summary>Tests the reactive stream bridges.</summary>
public class StreamTests
{
    /// <summary>Checks cold subscriptions and value preservation.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task SignalPreservesRows()
    {
        var signal = Rows().ToSignal();
        await Assert.That(string.Join(",", await signal.CollectArrayAsync())).IsEqualTo("1,2");
        await Assert.That(string.Join(",", await signal.CollectArrayAsync())).IsEqualTo("1,2");
    }

    /// <summary>Checks ordered asynchronous row callbacks.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task AsyncSignalProcessesRows()
    {
        var values = new List<int>();
        var signal = Rows().ForEachSignal((value, _) =>
        {
            values.Add(value);
            return ValueTask.CompletedTask;
        });
        await signal.AsSignal().CollectArrayAsync();
        await Assert.That(string.Join(",", values)).IsEqualTo("1,2");
    }

    /// <summary>Checks eager argument validation.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task RejectsNullArguments()
    {
        IAsyncEnumerable<int> missing = null!;
        await Assert.That(() => missing.ToSignal()).Throws<ArgumentNullException>();
        await Assert.That(() => missing.ForEachSignal(static (_, _) => ValueTask.CompletedTask)).Throws<ArgumentNullException>();
        await Assert.That(static () => Rows().ForEachSignal(null!)).Throws<ArgumentNullException>();
    }

    /// <summary>Checks callback errors reach signal observers.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task CallbackErrorsPropagate()
    {
        var signal = Rows().ForEachSignal(static (_, _) => ValueTask.FromException(new InvalidOperationException("callback")));
        await Assert.That(async () => await signal.AsSignal().CollectArrayAsync()).Throws<InvalidOperationException>();
    }

    /// <summary>Checks atomic ingestion for streamed and iterator inputs.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task InsertStreams()
    {
        var table = new Table<int, int>(static key => key);
        await Assert.That(await table.InsertFromAsync(Rows(), CancellationToken.None)).IsEqualTo(1L);
        var other = new Table<int, int>(static key => key);
        await Assert.That(await other.InsertAsync(new Queue<int>([1]))).IsEqualTo(1L);
        await Assert.That(async () => await other.InsertFromAsync(table.ReadAsync(), CancellationToken.None)).Throws<InvalidOperationException>();
        await Assert.That(other.Version).IsEqualTo(1L);
    }

    /// <summary>Inserts only on subscription and reports conflicts without partial writes.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task InsertOnSubscription()
    {
        var table = new Table<int, int>(static key => key);
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();
        await Assert.That(async () => await table.InsertFromAsync(Rows(), cancellation.Token)).Throws<OperationCanceledException>();
        var insert = Rows().InsertInto(table);
        await Assert.That(table.Version).IsEqualTo(0L);
        _ = await insert.AsSignal().CollectArrayAsync();
        await Assert.That(table.Current.Rows.ContainsKey(1)).IsTrue();
        await Assert.That(async () => await insert.AsSignal().CollectArrayAsync()).Throws<InvalidOperationException>();
        await Assert.That(table.Version).IsEqualTo(1L);
    }

    /// <summary>Creates two test rows.</summary>
    /// <returns>The rows.</returns>
    private static async IAsyncEnumerable<int> Rows()
    {
        await Task.CompletedTask;
        yield return 1;
        const int second = 2;
        yield return second;
    }
}
