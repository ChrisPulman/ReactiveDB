// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Platform;

namespace ReactiveDB.UI.Tests.Platform;

/// <summary>Tests that a second start hands its files to the application that is already running.</summary>
public sealed class RunningInstanceTests
{
    /// <summary>Files arrive in the first application. Applications with other settings do not receive them.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task FilesReachTheRunningApplication()
    {
        var profile = $"/profiles/{Guid.NewGuid():N}";
        await Assert.That(await new RunningInstance(profile).TryHandOverAsync(["/data/a.dbrx"])).IsFalse();
        using var closing = new CancellationTokenSource();
        var received = new TaskCompletionSource<string[]>(TaskCreationOptions.RunContinuationsAsynchronously);
        var listening = new RunningInstance(profile).ListenAsync(received.SetResult, closing.Token);
        while (!await new RunningInstance(profile).TryHandOverAsync([]))
        {
            await Task.Yield();
        }

        await Assert.That(await new RunningInstance($"{profile}2").TryHandOverAsync(["/data/b.dbrx"])).IsFalse();
        await Assert.That(await new RunningInstance(profile).TryHandOverAsync(["/data/é \"x\".dbrx", "/data/two.csv"])).IsTrue();
        await Assert.That(string.Join('|', await received.Task)).IsEqualTo("/data/é \"x\".dbrx|/data/two.csv");

        // A second application with the same settings does not take the place of the first one.
        await new RunningInstance(profile).ListenAsync(static _ => { }, CancellationToken.None);
        await closing.CancelAsync();
        await listening;
        await Assert.That(await new RunningInstance(profile).TryHandOverAsync([])).IsFalse();
    }
}
