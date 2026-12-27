// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using Row = System.Collections.Generic.IReadOnlyDictionary<string, object?>;

namespace ReactiveDB.Tests;

/// <summary>Checks published keyed state transfer and cancellation inside final recursive readers.</summary>
public sealed class KeyedFinalReaderTests
{
    /// <summary>Second seed key and incremental value.</summary>
    private const int Second = 2;

    /// <summary>Finite memory shared by the recursive operators.</summary>
    private const int Budget = 65_536;

    /// <summary>Restores already published reductions and discovery order when resident keys move to disk.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task PublishedSlotsSurviveTransfer()
    {
        using var account = new SqlQueryResources(Budget, long.MaxValue);
        var seed = Seed();
        var plan = new SqlRecursiveKey(seed, "id, SUM(v)");
        var slots = new List<SqlKeyedSlot>();
        const int count = 16;
        for (var i = 0; i < count; i++)
        {
            var slot = new SqlKeyedSlot(plan.Create(), i);
            slot.Fold(Candidate(i, 1));
            _ = slot.Publish(plan, (false, false));
            slots.Add(slot);
        }

        using (var store = new SqlKeyedSpillStore(account, plan, CancellationToken.None))
        {
            store.Seed(slots);
            for (var i = 0; i < count; i++)
            {
                var row = Candidate(i, Second);
                store.Append(plan.ReadKey(row), row, count + i);
            }

            await store.FoldAsync(new(), false, null);
            var rows = await store.ReadAsync(false).ToArrayAsync();
            await Assert.That(rows.Length).IsEqualTo(count);
            for (var i = 0; i < count; i++)
            {
                await Assert.That(rows[i]["id"]).IsEqualTo(i);
                await Assert.That(rows[i]["v"]).IsEqualTo(1M + Second);
            }
        }

        await SqlSpillFixture.ReleasedAsync(account);
    }

    /// <summary>A cancelled transfer releases every file and reservation it opened.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CancelledPublishedTransferReleasesStorage()
    {
        using var account = new SqlQueryResources(Budget, long.MaxValue);
        using var cancellation = new CancellationTokenSource();
        var plan = new SqlRecursiveKey(Seed(), "id, SUM(v)");
        var slot = new SqlKeyedSlot(plan.Create(), 0);
        slot.Fold(Candidate(1, Second));
        _ = slot.Publish(plan, (false, false));
        using (var store = new SqlKeyedSpillStore(account, plan, cancellation.Token))
        {
            await cancellation.CancelAsync();
            await Assert.That(() => store.Seed([slot])).Throws<OperationCanceledException>();
        }

        await SqlSpillFixture.ReleasedAsync(account);
    }

    /// <summary>A change-row limit failure disposes the active sorted stream and all owned storage.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ChangedRowsRespectBufferLimit()
    {
        using var account = new SqlQueryResources(Budget, long.MaxValue);
        using var limits = new SqlStatementLimits.Scope(new() { BufferRows = 1 });
        var plan = new SqlRecursiveKey(Seed(), "id");
        using (var store = new SqlKeyedSpillStore(account, plan, CancellationToken.None))
        {
            var row = Candidate(1, Second);
            store.Append(plan.ReadKey(row), row, 0);
            using var changes = new SqlRecursiveSpillBuffer(account, plan.Names);
            var budget = new SqlRecursionBudget();
            budget.Stage();
            var error = await Assert.That(async () => await store.FoldAsync(budget, false, changes)).Throws<InvalidOperationException>();
            await Assert.That(error!.Message).Contains("buffer_max_rows");
            await Assert.That(changes.Count).IsEqualTo(0);
        }

        await SqlSpillFixture.ReleasedAsync(account);
    }

    /// <summary>Exercises the final operator directly so cancellation reaches its owned final stream.</summary>
    /// <param name="mutual">Whether to run a component with two keyed members.</param>
    /// <param name="cancel">Whether to cancel after the first final result.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false, false)]
    [Arguments(false, true)]
    [Arguments(true, false)]
    [Arguments(true, true)]
    public async Task FinalReaderOwnsCancellation(bool mutual, bool cancel)
    {
        using var account = new SqlQueryResources(Budget, long.MaxValue);
        using var scope = new SqlStatementLimits.AccountScope(account);
        using var limits = new SqlStatementLimits.Scope(new() { QueryMemoryBytes = Budget });
        using var statement = new CancellationTokenSource();
        using var reader = new CancellationTokenSource();
        var seed = Seed();
        var empty = seed with { Rows = AsyncEnumerable.Empty<Row>() };
        SqlResult result;
        if (mutual)
        {
            SqlMutualRecursion.Plan[] plans = [new(seed, false, false, "id", seed), new(seed, false, false, "id", seed)];
            var component = new SqlMutualRecursion(plans, _ => [empty, empty], true, statement.Token);
            result = component.Read(0);
        }
        else
        {
            result = SqlKeyedRecursion.Bind(seed, "id", false, false, (_, _) => empty, statement.Token);
        }

        await using (var cursor = result.Rows.GetAsyncEnumerator(reader.Token))
        {
            await Assert.That(await cursor.MoveNextAsync()).IsTrue();
            await Assert.That(cursor.Current["id"]).IsEqualTo(1);
            if (cancel)
            {
                await reader.CancelAsync();
                await Assert.That(async () => await cursor.MoveNextAsync()).Throws<OperationCanceledException>();
            }
            else
            {
                await Assert.That(await cursor.MoveNextAsync()).IsTrue();
                await Assert.That(cursor.Current["id"]).IsEqualTo(Second);
                await Assert.That(await cursor.MoveNextAsync()).IsFalse();
            }
        }

        await SqlSpillFixture.ReleasedAsync(account);
    }

    /// <summary>Creates a normalized two-column recursive input.</summary>
    /// <returns>Input with a stable declaration.</returns>
    private static SqlResult Seed()
    {
        Row[] rows = [Candidate(1, 1), Candidate(Second, Second)];
        var seed = new SqlResult(["id", "v"], rows.ToAsyncEnumerable());
        return seed with { Origin = new SqlSetPlan(seed, seed, seed.Names, false, CancellationToken.None).Origin };
    }

    /// <summary>Creates an integer key and payload.</summary>
    /// <param name="id">Key.</param>
    /// <param name="value">Payload.</param>
    /// <returns>Candidate row.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Dictionary<string, object?> Candidate(int id, int value) => new() { ["id"] = id, ["v"] = value };
}
