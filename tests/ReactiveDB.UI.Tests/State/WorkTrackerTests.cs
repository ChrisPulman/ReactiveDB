// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Links;
using ReactiveDB.UI.State;

namespace ReactiveDB.UI.Tests.State;

/// <summary>Checks operations that run at the same time.</summary>
public sealed class WorkTrackerTests
{
    /// <summary>Operation that changes a source.</summary>
    private const string Merge = "Merging";

    /// <summary>Operation that changes nothing.</summary>
    private const string Read = "Reading";

    /// <summary>Half of the work.</summary>
    private const double Half = 0.5;

    /// <summary>Longest wait for an operation.</summary>
    private static readonly TimeSpan Limit = TestHangGuard.Duration;

    /// <summary>A source accepts one exclusive operation, and other work continues beside it.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SourceAcceptsOneExclusiveOperation()
    {
        using var work = new WorkTracker();
        var (source, gate) = (new object(), new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously));
        var first = work.RunAsync(new(Merge, source), (_, _) => gate.Task);
        var (accepted, _) = await work.RunAsync(new("Verifying", source), static (_, _) => Task.FromResult(true));
        await Assert.That(accepted).IsFalse();
        await Assert.That(work.Latest.Value.IsError).IsTrue();
        await Assert.That(work.Latest.Value.Text).Contains(Merge);
        var (parallel, _) = await work.RunAsync(Read, static _ => Task.FromResult(true));
        await Assert.That(parallel).IsTrue();
        await Assert.That(work.Items.Value.Count).IsEqualTo(1);
        gate.SetResult(1);
        await Assert.That((await first).Result).IsEqualTo(1);
        await Assert.That(work.Items.Value).IsEmpty();
        await Assert.That(work.Reserved(source)).IsNull();
    }

    /// <summary>Canceling one operation reports it and leaves the others alone.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CancelStopsOneOperation()
    {
        using var work = new WorkTracker();
        var gate = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        var kept = work.RunAsync("Kept", _ => gate.Task);
        var stopped = work.RunAsync("Stopped", static async token =>
        {
            await Task.Delay(Timeout.Infinite, token);
            return 0;
        });
        await Task.Run(() => work.Items.Value[1].Cancel());
        var (succeeded, _) = await stopped.WaitAsync(Limit);
        await Assert.That(succeeded).IsFalse();
        await Assert.That(work.Latest.Value.IsError).IsFalse();
        await Assert.That(work.Latest.Value.Text).IsEqualTo("Canceled: Stopped.");
        gate.SetResult(1);
        await Assert.That((await kept).Succeeded).IsTrue();
    }

    /// <summary>A canceled command that may have been executed is reported as a problem, not as canceled.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CancelKeepsUncertainCommands()
    {
        const string warning = "The command may have been executed.";
        using var work = new WorkTracker();
        var gate = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        var running = work.RunAsync("Running", _ => gate.Task);
        work.Items.Value[0].Cancel();
        gate.SetException(new UncertainCommandException(warning));
        await Assert.That((await running.WaitAsync(Limit)).Succeeded).IsFalse();
        await Assert.That(work.Latest.Value.IsError).IsTrue();
        await Assert.That(work.Latest.Value.Text).IsEqualTo(warning);
    }

    /// <summary>Progress keeps its text when only the amount changes.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ProgressKeepsItsText()
    {
        using var item = new WorkItem(new("Copying"));
        item.Report(new("customers"));
        item.Report(new(null, Half));
        await Assert.That(item.Progress).IsEqualTo(new("customers", Half));
        await Assert.That(WorkProgress.Rows(1).Text).IsEqualTo("1 row");
    }

    /// <summary>The next successful action removes an error that was shown before it, but not a newer one.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SuccessRemovesOlderError()
    {
        using var work = new WorkTracker();
        work.Report(new InvalidOperationException("first problem"));
        await Assert.That(work.Latest.Value.IsError).IsTrue();
        _ = await work.RunAsync(Read, static _ => Task.FromResult(true));
        await Assert.That(work.Latest.Value.Text).IsEmpty();
        _ = await work.RunAsync(Read, _ =>
        {
            work.Report(new InvalidOperationException("second problem"));
            return Task.FromResult(true);
        });
        await Assert.That(work.Latest.Value.Text).Contains("second problem");
    }
}
