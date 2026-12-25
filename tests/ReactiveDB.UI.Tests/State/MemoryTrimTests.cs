// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.State;

namespace ReactiveDB.UI.Tests.State;

/// <summary>Checks when memory is returned to the operating system, and that a large heap never stops the application.</summary>
public sealed class MemoryTrimTests
{
    /// <summary>Values in each imported row.</summary>
    private const int Columns = 2;

    /// <summary>A time in seconds that is long enough for everything that could still wait.</summary>
    private const int LongWait = 60;

    /// <summary>Clean-up of a large heap.</summary>
    private const string Large = "collect collect ";

    /// <summary>Compacting while nobody uses the application.</summary>
    private const string Compact = "compact ";

    /// <summary>Seconds of one clean-up.</summary>
    private const int CleanUp = 2;

    /// <summary>Clean-up of a small heap.</summary>
    private const string Small = "collect compact ";

    /// <summary>One large import causes one clean-up, however many requests arrive while it waits.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CleansUpOnce()
    {
        var time = new ManualTime();
        var memory = new FakeMemory();
        using var trim = new MemoryTrim(time, memory);
        time.Advance(1);
        await Assert.That(memory.Log).IsEmpty();
        trim.AfterImport(MemoryTrim.ManyValues, Columns);
        trim.AfterImport(MemoryTrim.ManyValues, Columns);
        time.Advance(LongWait);
        await Assert.That(memory.Log).IsEqualTo(Small);
    }

    /// <summary>A large heap is only cleaned up in the background, because compacting it would stop the application for seconds.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task LargeHeapsAreNotCompacted()
    {
        var time = new ManualTime();
        var memory = new FakeMemory { Used = MemoryTrim.QuickHeap + 1 };
        using var trim = new MemoryTrim(time, memory);
        trim.AfterImport(MemoryTrim.ManyValues, Columns);
        time.Advance(LongWait);
        await Assert.That(memory.Log).IsEqualTo(Large);
    }

    /// <summary>A large heap is cleaned up once more when the runtime gives up the arrays that it lent out, and then never again.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task LargeHeapsAreCleanedUpAgain()
    {
        var time = new ManualTime();
        var memory = new FakeMemory { Used = MemoryTrim.LongAwayHeap + 1 };
        using var trim = new MemoryTrim(time, memory);
        trim.AfterOpening();
        time.Advance((int)MemoryTrim.LateInterval.TotalSeconds + CleanUp + CleanUp);
        await Assert.That(memory.Log).IsEqualTo(Large + Large);
        time.Advance(LongWait + LongWait);
        await Assert.That(memory.Log).IsEqualTo(Large + Large);
    }

    /// <summary>A heap of medium size is compacted once, when nobody has used the application for a while.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task WaitsUntilTheUserIsAway()
    {
        var time = new ManualTime();
        var memory = new FakeMemory { Used = MemoryTrim.AwayHeap };
        using var trim = new MemoryTrim(time, memory);
        trim.AfterOpening();
        time.Advance((int)MemoryTrim.LateInterval.TotalSeconds);
        trim.Touch();
        time.Advance((int)MemoryTrim.AwayTime.TotalSeconds - 1);
        await Assert.That(memory.Log).IsEqualTo(Large + Large);
        trim.Touch();
        time.Advance((int)MemoryTrim.AwayTime.TotalSeconds - 1);
        await Assert.That(memory.Log).IsEqualTo(Large + Large);
        time.Advance(1);
        await Assert.That(memory.Log).IsEqualTo(Large + Large + Compact);
        time.Advance(LongWait + LongWait);
        await Assert.That(memory.Log).IsEqualTo(Large + Large + Compact);
    }

    /// <summary>Compacting a larger heap takes seconds, so it waits until the user has probably left.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task WaitsLongerWithLargerHeaps()
    {
        var time = new ManualTime();
        var memory = new FakeMemory { Used = MemoryTrim.AwayHeap + 1 };
        using var trim = new MemoryTrim(time, memory);
        trim.AfterOpening();
        time.Advance((int)MemoryTrim.LateInterval.TotalSeconds);
        trim.Touch();
        time.Advance((int)MemoryTrim.LongAwayTime.TotalSeconds - 1);
        await Assert.That(memory.Log).IsEqualTo(Large + Large);
        time.Advance(1);
        await Assert.That(memory.Log).IsEqualTo(Large + Large + Compact);
    }

    /// <summary>The second step waits until the background collection has finished, but not forever.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task WaitsForTheCollection()
    {
        var time = new ManualTime();
        var memory = new FakeMemory { IsQuick = false };
        using var trim = new MemoryTrim(time, memory);
        trim.AfterImport(MemoryTrim.ManyValues, Columns);
        time.Advance(CleanUp + 1);
        await Assert.That(memory.Log).IsEqualTo("collect ");
        memory.Finished++;
        time.Advance(1);
        await Assert.That(memory.Log).IsEqualTo(Small);
        trim.AfterImport(MemoryTrim.ManyValues, Columns);
        time.Advance(MemoryTrim.LongestCollection + 1);
        await Assert.That(memory.Log).IsEqualTo($"{Small}{Small}");
    }

    /// <summary>A request during a clean-up is not lost, because more memory can be free by then.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task LateRequestsAreKept()
    {
        var time = new ManualTime();
        var memory = new FakeMemory();
        using var trim = new MemoryTrim(time, memory);
        trim.AfterImport(MemoryTrim.ManyValues, Columns);
        time.Advance(1);
        trim.AfterImport(MemoryTrim.ManyValues, Columns);
        time.Advance(LongWait);
        await Assert.That(memory.Log).IsEqualTo($"{Small}{Small}");
    }

    /// <summary>A clean-up waits until every query has ended.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task WaitsForQueries()
    {
        var time = new ManualTime();
        var memory = new FakeMemory();
        using var trim = new MemoryTrim(time, memory);
        var first = trim.BeginQuery();
        var second = trim.BeginQuery();
        trim.AfterImport(MemoryTrim.ManyValues, Columns);
        time.Advance(LongWait);
        first.Dispose();
        first.Dispose();
        time.Advance(1);
        await Assert.That(memory.Log).IsEmpty();
        second.Dispose();
        time.Advance(LongWait);
        await Assert.That(memory.Log).IsEqualTo(Small);
    }

    /// <summary>Queries that needed much memory cause one clean-up. What is still in use afterwards does not cause another one.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CleansUpAfterLargeQueries()
    {
        var time = new ManualTime();
        var memory = new FakeMemory { Used = MemoryTrim.LargeGrowth };
        using var trim = new MemoryTrim(time, memory);
        trim.BeginQuery().Dispose();
        time.Advance(LongWait);
        await Assert.That(memory.Log).IsEmpty();
        memory.Used++;
        trim.BeginQuery().Dispose();
        time.Advance(LongWait);
        trim.BeginQuery().Dispose();
        time.Advance(LongWait);
        await Assert.That(memory.Log).IsEqualTo(Large + Large + Compact);
    }

    /// <summary>Closing a source is followed by a clean-up when much memory is in use.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CleansUpAfterClosing()
    {
        var time = new ManualTime();
        var memory = new FakeMemory { Used = MemoryTrim.LargeHeap };
        using var trim = new MemoryTrim(time, memory);
        trim.AfterClosing();
        time.Advance(LongWait);
        await Assert.That(memory.Log).IsEmpty();
        memory.Used++;
        trim.AfterClosing();
        time.Advance(LongWait);
        await Assert.That(memory.Log).IsEqualTo(Small);
    }

    /// <summary>The clean-up starts a moment after a source has closed. The code that closed it still holds its rows until then.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task WaitsUntilTheRowsAreFree()
    {
        var time = new ManualTime();
        using var trim = new MemoryTrim(time, new FakeMemory { Used = MemoryTrim.QuickHeap + 1 });
        trim.AfterClosing();
        await Assert.That(time.Due > TimeSpan.Zero).IsTrue();
    }

    /// <summary>Small databases and imports are not worth a clean-up.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task IgnoresSmallWork()
    {
        var time = new ManualTime();
        var memory = new FakeMemory();
        using var trim = new MemoryTrim(time, memory);
        memory.Used = MemoryTrim.LargeHeap;
        trim.AfterOpening();
        trim.AfterImport(1, 1);
        time.Advance(LongWait);
        await Assert.That(memory.Log).IsEmpty();
        memory.Used++;
        trim.AfterOpening();
        time.Advance(LongWait);
        await Assert.That(memory.Log).IsEqualTo(Small);
    }

    /// <summary>The clean-up of the process finishes and is recognized as finished.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ProcessMemoryReportsProgress()
    {
        var memory = new ProcessMemory();
        var before = memory.Finished;
        memory.Compact();
        await Assert.That(memory.Finished).IsGreaterThan(before);
        await Assert.That(memory.Used).IsGreaterThan(0);
        before = memory.Finished;
        memory.Collect();
        for (var attempt = 0; attempt < LongWait && memory.Finished == before; attempt++)
        {
            await Task.Delay(TimeSpan.FromSeconds(1));
        }

        await Assert.That(memory.Finished).IsGreaterThan(before);
    }
}
