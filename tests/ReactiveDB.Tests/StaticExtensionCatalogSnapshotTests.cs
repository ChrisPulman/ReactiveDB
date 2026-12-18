// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies coherent catalog publication.</summary>
public sealed class StaticExtensionCatalogSnapshotTests
{
    /// <summary>Supported contract version.</summary>
    private const string Version = "1.0.0";

    /// <summary>Captures stable views while activation and disposal progress.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task AtomicPublication()
    {
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var registry = new StaticExtensionRegistry<object, object>([new("sample", Version, (Version, Version), [], [], ([], [], []), static _ => new object())]);
        await using var dispatcher = new StaticExtensionCommandDispatcher<object, object>(
            registry,
            Version,
            async (_, _) =>
        {
            entered.SetResult();
            await release.Task;
            return new object();
        },
            static _ => ValueTask.CompletedTask);
        var statement = dispatcher.CaptureStatement();
        var old = dispatcher.CaptureCatalog(statement);
        await Assert.That(() => dispatcher.CaptureCatalog(null!)).Throws<ArgumentNullException>();
        var loading = dispatcher.TryExecuteAsync("INSTALL AND LOAD sample", CancellationToken.None).AsTask();
        await entered.Task;
        await Assert.That(dispatcher.CaptureCatalog()[0].Installed).IsFalse();
        await Assert.That(dispatcher.CaptureCatalog()[0].Loaded).IsFalse();
        release.SetResult();
        await loading;
        var loaded = dispatcher.CaptureCatalog();
        await Assert.That(loaded[0].Installed).IsTrue();
        await Assert.That(loaded[0].Loaded).IsTrue();
        await dispatcher.DisposeAsync();
        await Assert.That(dispatcher.CaptureCatalog()[0].Loaded).IsFalse();
        await Assert.That(dispatcher.CaptureCatalog()[0].Installed).IsFalse();
        await Assert.That(old[0].Installed).IsFalse();
        await Assert.That(loaded[0].Loaded).IsTrue();
        await Assert.That(dispatcher.CaptureCatalog(statement)[0].Loaded).IsFalse();
        await Assert.That(statement.Loaded.Count).IsEqualTo(0);
    }

    /// <summary>Failed activation preserves the committed installation view.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task FailedActivation()
    {
        var registry = new StaticExtensionRegistry<object, object>([new("sample", Version, (Version, Version), [], [], ([], [], []), static _ => new object())]);
        await using var dispatcher = new StaticExtensionCommandDispatcher<object, object>(
            registry,
            Version,
            static (_, _) => throw new InvalidOperationException(),
            static _ => ValueTask.CompletedTask);
        await dispatcher.TryExecuteAsync("INSTALL sample", CancellationToken.None);
        await Assert.That(async () => await dispatcher.TryExecuteAsync("LOAD sample", CancellationToken.None)).Throws<InvalidOperationException>();
        var snapshot = dispatcher.CaptureCatalog();
        await Assert.That(snapshot[0].Installed).IsTrue();
        await Assert.That(snapshot[0].Loaded).IsFalse();
    }
}
