// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exercises database local SQL extension dispatch.</summary>
public sealed class StaticExtensionCommandDispatcherTests
{
    /// <summary>Selected engine contract version.</summary>
    private const string Version = "1.0.0";

    /// <summary>Selected extension identifier.</summary>
    private const string Name = "sample";

    /// <summary>EXT-01 installation and repeated load respect lifecycle ownership.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task InstallationAndLoading()
    {
        var calls = 0;
        var releases = 0;
        var registry = Registry();
        var dispatcher = new StaticExtensionCommandDispatcher<object, object>(
            registry,
            Version,
            (_, _) =>
        {
            calls++;
            return ValueTask.FromResult(new object());
        },
            _ =>
        {
            releases++;
            return ValueTask.CompletedTask;
        });
        await Assert.That(await dispatcher.TryExecuteAsync("INSTALL SAMPLE", CancellationToken.None)).IsTrue();
        await Assert.That(dispatcher.Installed.Contains(Name)).IsTrue();
        await Assert.That(dispatcher.Loaded.Count).IsEqualTo(0);
        await Assert.That(calls).IsEqualTo(0);
        await Assert.That(await dispatcher.TryExecuteAsync("LOAD SaMpLe", CancellationToken.None)).IsTrue();
        var service = dispatcher.Loaded[Name];
        await Assert.That(await dispatcher.TryExecuteAsync("FORCE INSTALL AND LOAD sample;", CancellationToken.None)).IsTrue();
        await Assert.That(dispatcher.Loaded[Name]).IsSameReferenceAs(service);
        await Assert.That(calls).IsEqualTo(1);
        await dispatcher.DisposeAsync();
        await Assert.That(releases).IsEqualTo(1);
        await Assert.That(dispatcher.Loaded.Count).IsEqualTo(0);
    }

    /// <summary>EXT-02 rejects unknown and dynamic names before activation.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task RejectionAndIsolation()
    {
        await using var dispatcher = Create();
        await using var other = Create();
        await Assert.That(await dispatcher.TryExecuteAsync("SELECT 'unclosed", CancellationToken.None)).IsFalse();
        await Assert.That(async () => await dispatcher.TryExecuteAsync("LOAD unknown", CancellationToken.None)).Throws<ArgumentException>();
        await Assert.That(async () => await dispatcher.TryExecuteAsync("INSTALL sample FROM remote", CancellationToken.None)).Throws<NotSupportedException>();
        await Assert.That(async () => await dispatcher.TryExecuteAsync("LOAD", CancellationToken.None)).Throws<FormatException>();
        await Assert.That(async () => await dispatcher.TryExecuteAsync(null!, CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(dispatcher.Installed.Count).IsEqualTo(0);
        await Assert.That(await dispatcher.TryExecuteAsync("INSTALL AND LOAD sample", CancellationToken.None)).IsTrue();
        await Assert.That(other.Loaded.Count).IsEqualTo(0);
        await Assert.That(other.Installed.Count).IsEqualTo(0);
        await Assert.That(static () => new StaticExtensionCommandDispatcher<object, object>(
            null!,
            Version,
            static (_, _) => ValueTask.FromResult(new object()),
            static _ => ValueTask.CompletedTask)).Throws<ArgumentNullException>();
    }

    /// <summary>EXT-03 awaits activation and propagates cancellation without publication.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task AwaitAndCancel()
    {
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var cancellation = new CancellationTokenSource();
        await using var dispatcher = new StaticExtensionCommandDispatcher<object, object>(
            Registry(),
            Version,
            async (_, token) =>
        {
            await Assert.That(token).IsEqualTo(cancellation.Token);
            entered.SetResult();
            await release.Task;
            return new object();
        },
            static _ => ValueTask.CompletedTask);
        var loading = dispatcher.TryExecuteAsync("LOAD sample", cancellation.Token).AsTask();
        await entered.Task;
        await Assert.That(loading.IsCompleted).IsFalse();
        await Assert.That(dispatcher.Loaded.Count).IsEqualTo(0);
        await cancellation.CancelAsync();
        release.SetResult();
        await Assert.That(async () => await loading).Throws<OperationCanceledException>();
        await Assert.That(dispatcher.Loaded.Count).IsEqualTo(0);
        await Assert.That(dispatcher.Installed.Count).IsEqualTo(0);
    }

    /// <summary>Combined commands roll back installation when activation fails.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task CombinedFailure()
    {
        await using var dispatcher = new StaticExtensionCommandDispatcher<object, object>(
            Registry(),
            Version,
            static (_, _) => throw new InvalidOperationException("activation"),
            static _ => ValueTask.CompletedTask);
        await Assert.That(async () => await dispatcher.TryExecuteAsync("INSTALL AND LOAD sample", CancellationToken.None)).Throws<InvalidOperationException>();
        await Assert.That(dispatcher.Installed.Count).IsEqualTo(0);
        await Assert.That(dispatcher.Loaded.Count).IsEqualTo(0);
        await Assert.That(await dispatcher.TryExecuteAsync("INSTALL sample", CancellationToken.None)).IsTrue();
        await Assert.That(async () => await dispatcher.TryExecuteAsync("LOAD sample", CancellationToken.None)).Throws<InvalidOperationException>();
        await Assert.That(dispatcher.Installed.Contains(Name)).IsTrue();
    }

    /// <summary>Creates an isolated dispatcher.</summary>
    /// <returns>The dispatcher.</returns>
    private static StaticExtensionCommandDispatcher<object, object> Create() => new(Registry(), Version, static (_, _) => ValueTask.FromResult(new object()), static _ => ValueTask.CompletedTask);

    /// <summary>Creates a registry with a single rooted service.</summary>
    /// <returns>The selected registry.</returns>
    private static StaticExtensionRegistry<object, object> Registry() => new([new(Name, Version, (Version, Version), [], [], ([], [], []), static _ => new object())]);
}
