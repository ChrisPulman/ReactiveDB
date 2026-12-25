// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using ReactiveDB.UI.State;
using ReactiveDB.UI.State.Transfer;

namespace ReactiveDB.UI.Tests.State;

/// <summary>Checks which work belongs to which key or click.</summary>
public sealed class UserStepsTests
{
    /// <summary>Work belongs to its key on every way through other threads, and is late on all of them after the next key.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task WorkBelongsToItsKey()
    {
        var steps = new UserSteps();
        using var work = new WorkTracker();
        using var latest = new LatestWork();
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        steps.Count();
        steps.Enter();
        var course = steps.Course;
        await Assert.That(steps.IsLate).IsFalse();
        Task<(bool IsLate, bool IsSame)>[] running =
        [
            FollowAsync(),
            Task.Run(FollowAsync),
            TrackAsync(),
            ReadAsync(),
        ];
        steps.Leave();
        await Assert.That(steps.Course).IsNull();
        await Assert.That(steps.IsLate).IsFalse();
        steps.Count();
        gate.SetResult();
        foreach (var answer in await Task.WhenAll(running))
        {
            await Assert.That(answer).IsEqualTo((true, true));
        }

        async Task<(bool IsLate, bool IsSame)> FollowAsync()
        {
            await gate.Task.ConfigureAwait(false);
            return (steps.IsLate, ReferenceEquals(course, steps.Course));
        }

        async Task<(bool IsLate, bool IsSame)> TrackAsync() => (await work.RunAsync("Reading", _ => FollowAsync())).Result;

        async Task<(bool IsLate, bool IsSame)> ReadAsync() => (await latest.RunAsync(_ => FollowAsync())).Answer;
    }

    /// <summary>An answer continues the work that has asked, also for everyone who waits for it, and not other work.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task AnswerContinuesItsWork()
    {
        var steps = new UserSteps();
        steps.Enter();
        var otherGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var isOtherLate = LateAfterAsync(otherGate.Task);
        steps.Count();
        steps.Enter();
        steps.Count();
        await Assert.That(steps.IsLate).IsTrue();
        await AnswerAsync();
        await Assert.That(steps.IsLate).IsFalse();
        otherGate.SetResult();
        await Assert.That(await isOtherLate).IsTrue();

        async Task AnswerAsync()
        {
            await Task.Yield();
            steps.Continue();
        }

        async Task<bool> LateAfterAsync(Task gate)
        {
            await gate.ConfigureAwait(false);
            return steps.IsLate;
        }
    }

    /// <summary>Work that runs once at a time is not late after the user has asked for it again, and can start again after its end.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task AskingAgainContinuesTheWork()
    {
        var steps = new UserSteps();
        var (work, starts) = (new SingleWork(steps), 0);
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        List<bool> late = [];
        var first = Press();
        await Assert.That(work.IsRunning).IsTrue();
        steps.Count();
        await Assert.That(ReferenceEquals(Press(), first)).IsTrue();
        gate.SetResult();
        await first;
        await Assert.That(starts).IsEqualTo(1);
        await Assert.That(late[0]).IsFalse();
        await Assert.That(work.IsRunning).IsFalse();

        // Without another request it is late.
        gate = new(TaskCreationOptions.RunContinuationsAsynchronously);
        first = Press();
        steps.Count();
        gate.SetResult();
        await first;
        await Assert.That(starts).IsEqualTo(1 + 1);
        await Assert.That(late[1]).IsTrue();

        Task Press()
        {
            steps.Count();
            steps.Enter();
            var running = work.RunAsync(RunAsync);
            steps.Leave();
            return running;
        }

        async Task RunAsync()
        {
            starts++;
            await gate.Task.ConfigureAwait(false);
            late.Add(steps.IsLate);
        }
    }

    /// <summary>A command begins a course of events only when it is not a part of one, and never changes its caller.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CommandKeepsTheCourseOfItsCaller()
    {
        var steps = new UserSteps();
        await Assert.That(await RunAsync()).IsNotNull();
        await Assert.That(steps.Course).IsNull();
        steps.Enter();
        var course = steps.Course;
        steps.Count();
        await Assert.That(await RunAsync()).IsSameReferenceAs(course);
        await Assert.That(steps.IsLate).IsTrue();

        // Timers and signals keep the course for as long as they exist. It must not hold a page or a source.
        await Assert.That(course).IsTypeOf<StrongBox<long>>();

        async Task<object?> RunAsync()
        {
            steps.Begin();
            await Task.Yield();
            return steps.Course;
        }
    }

    /// <summary>Work that nobody asked for is late from the start, until the user answers its question.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task WorkOfNobodyIsLate()
    {
        var steps = new UserSteps();
        await Assert.That(await CheckAsync()).IsEqualTo((true, false));
        await Assert.That(steps.IsLate).IsFalse();

        async Task<(bool Before, bool After)> CheckAsync()
        {
            steps.BeginAlone();
            await Task.Yield();
            var before = steps.IsLate;
            steps.Continue();
            return (before, steps.IsLate);
        }
    }
}
