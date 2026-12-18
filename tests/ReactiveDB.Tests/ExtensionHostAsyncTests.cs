// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies asynchronous scoped activation.</summary>
public sealed class ExtensionHostAsyncTests
{
    /// <summary>Declared setting key.</summary>
    private const string Visible = "visible";

    /// <summary>Reservations survive cancellation until asynchronous rollback completes.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task HeldLeaseAndRollback()
    {
        var policy = new ExtensionHostPolicy([], new Dictionary<string, string> { [Visible] = "yes", ["secret"] = "hidden" }, 1, 1);
        using var cancellation = new CancellationTokenSource();
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var activation = policy.ActivateAsync(
            [],
            [Visible, "missing", Visible],
            1,
            async (settings, token) =>
            {
                await Assert.That(settings.Count).IsEqualTo(1);
                await Assert.That(settings[Visible]).IsEqualTo("yes");
                entered.SetResult();
                await release.Task;
                token.ThrowIfCancellationRequested();
                return 1;
                },
            cancellation.Token).AsTask();
        await entered.Task;
        await cancellation.CancelAsync();
        await Assert.That(policy.Budget.Usage).IsEqualTo((1L, 1));
        await Assert.That(() => policy.Budget.Reserve(0)).Throws<InvalidOperationException>();
        release.SetResult();
        await Assert.That(async () => await activation).Throws<OperationCanceledException>();
        await Assert.That(policy.Budget.Usage).IsEqualTo((0L, 0));
        await Assert.That(await policy.ActivateAsync([], [], 1, static (_, _) => ValueTask.FromResult(1), CancellationToken.None)).IsEqualTo(1);
    }

    /// <summary>Invalid declarations, failures and early cancellation release all resources.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task InvalidAndFailedActivation()
    {
        var policy = new ExtensionHostPolicy([], new Dictionary<string, string>(), 1, 1);
        await Assert.That(async () => await policy.ActivateAsync<int>([], [], 1, null!, CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(async () => await policy.ActivateAsync([], null!, 1, static (_, _) => ValueTask.FromResult(1), CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(async () => await policy.ActivateAsync([], [" "], 1, static (_, _) => ValueTask.FromResult(1), CancellationToken.None)).Throws<ArgumentException>();
        await Assert.That(async () => await policy.ActivateAsync<int>([], [], 1, static (_, _) => throw new InvalidOperationException(), CancellationToken.None)).Throws<InvalidOperationException>();
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();
        await Assert.That(async () => await policy.ActivateAsync([], [], 1, static (_, _) => ValueTask.FromResult(1), cancellation.Token)).Throws<OperationCanceledException>();
        await Assert.That(policy.Budget.Usage).IsEqualTo((0L, 0));
    }
}
