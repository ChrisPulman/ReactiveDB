// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks the awaitable that moves library work off a blocked caller.</summary>
public sealed class ThreadPoolYieldTests
{
    /// <summary>Awaiting the yield always resumes on a thread-pool thread, even from a dedicated thread.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task ResumesOnTheThreadPool()
    {
        var resumed = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var callerId = 0;
        var thread = new Thread(() =>
        {
            callerId = Environment.CurrentManagedThreadId;
            _ = Run();
        }) { IsBackground = true };
        thread.Start();
        await Assert.That(await resumed.Task).IsTrue();

        async Task Run()
        {
            var yielder = AsyncWork.Yield();
            var before = yielder.IsCompleted;
            await yielder;
            resumed.SetResult(!before && Thread.CurrentThread.IsThreadPoolThread && Environment.CurrentManagedThreadId != callerId);
        }
    }

    /// <summary>Reading the result without awaiting is rejected.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task ResultRequiresAnAwait() => await Assert.That(static () => AsyncWork.Yield().GetResult()).Throws<InvalidOperationException>();
}
