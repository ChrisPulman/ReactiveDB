// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using TUnit.Assertions;
using TUnit.Core;

namespace ReactiveDB.Tests;

/// <summary>Exercises database scoped activation ownership.</summary>
public class StaticExtensionLifecycleTests
{
    /// <summary>Identifier shared by dependency scenarios.</summary>
    private const string Dependency = "dependency";

    /// <summary>Concurrent repeated loads publish once and shutdown reverses dependencies.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task LoadsOnceAndDisposesInReverseOrder()
    {
        const int expectedServices = 2;
        const int callers = 4;
        var events = new List<string>();
        var lifecycle = new StaticExtensionLifecycle<string, string>(
            [Dependency, "root"],
            static name => name,
            static name => name == "root" ? [Dependency] : [],
            (name, _) =>
        {
            events.Add(name);
            return ValueTask.FromResult(name);
        },
            name =>
        {
            events.Add($"dispose:{name}");
            return ValueTask.CompletedTask;
        });
        await lifecycle.ExecuteAsync("root", true, false, CancellationToken.None);
        await lifecycle.ExecuteAsync("root", true, false, CancellationToken.None);
        await Assert.That(lifecycle.Installed.Count).IsEqualTo(1);
        await Assert.That(lifecycle.Loaded.Count).IsEqualTo(0);
        var tasks = new Task[callers];
        for (var index = 0; index < tasks.Length; index++)
        {
            tasks[index] = lifecycle.ExecuteAsync("root", false, true, CancellationToken.None).AsTask();
        }

        await Task.WhenAll(tasks);
        await Assert.That(lifecycle.Loaded.Count).IsEqualTo(expectedServices);
        await Assert.That(lifecycle.Installed.Count).IsEqualTo(expectedServices);
        await lifecycle.DisposeAsync();
        await lifecycle.DisposeAsync();
        await Assert.That(string.Join(",", events)).IsEqualTo("dependency,root,dispose:root,dispose:dependency");
    }

    /// <summary>Failure never exposes partially activated dependencies.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task FailureRollsBackStaging()
    {
        var disposed = new List<string>();
        await using var lifecycle = new StaticExtensionLifecycle<string, string>(
            [Dependency, "root"],
            static name => name,
            static name => name == "root" ? [Dependency] : [],
            static (name, _) => name == "root" ? throw new InvalidOperationException("activation") : ValueTask.FromResult(name),
            name =>
        {
            disposed.Add(name);
            return ValueTask.CompletedTask;
        });
        await Assert.That(async () => await lifecycle.ExecuteAsync("root", true, true, CancellationToken.None)).Throws<InvalidOperationException>();
        await Assert.That(lifecycle.Loaded.Count).IsEqualTo(0);
        await Assert.That(string.Join(",", disposed)).IsEqualTo(Dependency);
        await Assert.That(lifecycle.Installed.Count).IsEqualTo(0);
    }

    /// <summary>Cancellation after staging releases the instance before publication.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task CancellationRollsBack()
    {
        using var cancellation = new CancellationTokenSource();
        var released = false;
        await using var lifecycle = new StaticExtensionLifecycle<string, string>(
            ["root"],
            static name => name,
            static _ => [],
            async (name, _) =>
        {
            await cancellation.CancelAsync();
            return name;
        },
            _ =>
        {
            released = true;
            return ValueTask.CompletedTask;
        });
        await Assert.That(async () => await lifecycle.ExecuteAsync("root", false, true, cancellation.Token)).Throws<OperationCanceledException>();
        await Assert.That(lifecycle.Loaded.Count).IsEqualTo(0);
        await Assert.That(released).IsTrue();
        await Assert.That(lifecycle.Installed.Count).IsEqualTo(0);
    }

    /// <summary>Invalid commands and shutdown reject further work.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task GuardsCommandsAndPlans()
    {
        static StaticExtensionLifecycle<string, string> Create(ImmutableArray<string> plan) => new(
            plan,
            static name => name,
            static _ => [],
            static (name, _) => ValueTask.FromResult(name),
            static _ => ValueTask.CompletedTask);
        await Assert.That(static () => Create(default)).Throws<ArgumentException>();
        await Assert.That(static () => new StaticExtensionLifecycle<string, string>(
            [],
            null!,
            static _ => [],
            static (name, _) => ValueTask.FromResult(name),
            static _ => ValueTask.CompletedTask)).Throws<ArgumentNullException>();
        await Assert.That(static () => new StaticExtensionLifecycle<string, string>(
            [],
            static name => name,
            null!,
            static (name, _) => ValueTask.FromResult(name),
            static _ => ValueTask.CompletedTask)).Throws<ArgumentNullException>();
        await Assert.That(static () => new StaticExtensionLifecycle<string, string>(
            [],
            static name => name,
            static _ => [],
            null!,
            static _ => ValueTask.CompletedTask)).Throws<ArgumentNullException>();
        await Assert.That(static () => new StaticExtensionLifecycle<string, string>(
            [],
            static name => name,
            static _ => [],
            static (name, _) => ValueTask.FromResult(name),
            null!)).Throws<ArgumentNullException>();
        var lifecycle = Create(["root"]);
        await Assert.That(async () => await lifecycle.ExecuteAsync(" ", true, true, CancellationToken.None)).Throws<ArgumentException>();
        await Assert.That(async () => await lifecycle.ExecuteAsync("missing", true, true, CancellationToken.None)).Throws<ArgumentException>();
        await Assert.That(async () => await lifecycle.ExecuteAsync("root", false, false, CancellationToken.None)).Throws<ArgumentException>();
        await lifecycle.DisposeAsync();
        await Assert.That(async () => await lifecycle.ExecuteAsync("root", true, true, CancellationToken.None)).Throws<ObjectDisposedException>();
    }

    /// <summary>Cleanup continues after failures and reports all disposal errors.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task CleanupAggregatesFailures()
    {
        const int expectedServices = 2;
        var count = 0;
        var lifecycle = new StaticExtensionLifecycle<string, string>(
            ["first", "root"],
            static name => name,
            static name => name == "root" ? ["first"] : [],
            static (name, _) => ValueTask.FromResult(name),
            _ =>
        {
            count++;
            throw new InvalidOperationException("dispose");
        });
        await lifecycle.ExecuteAsync("root", true, true, CancellationToken.None);
        await Assert.That(async () => await lifecycle.DisposeAsync()).Throws<AggregateException>();
        await Assert.That(count).IsEqualTo(expectedServices);
        await Assert.That(lifecycle.Loaded.Count).IsEqualTo(0);
        await lifecycle.DisposeAsync();
    }

    /// <summary>Missing or inverted dependencies reject activation without publication.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task InvalidDependenciesFail()
    {
        await using var lifecycle = new StaticExtensionLifecycle<string, string>(
            ["root"],
            static name => name,
            static _ => ["missing"],
            static (name, _) => ValueTask.FromResult(name),
            static _ => ValueTask.CompletedTask);
        await Assert.That(async () => await lifecycle.ExecuteAsync("root", true, true, CancellationToken.None)).Throws<InvalidOperationException>();
        await Assert.That(lifecycle.Loaded.Count).IsEqualTo(0);
    }

    /// <summary>Readers see no staged entries while a factory is suspended.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task PublicationWaitsForEntirePlan()
    {
        const int expectedServices = 2;
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var resume = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var activations = 0;
        await using var lifecycle = new StaticExtensionLifecycle<string, string>(
            ["unrelated", Dependency, "root"],
            static name => name,
            static name => name == "root" ? [Dependency] : [],
            async (name, token) =>
            {
                activations++;
                if (name == "root")
                {
                    entered.SetResult();
                    await resume.Task.WaitAsync(token);
                }

                return name;
            },
            static _ => ValueTask.CompletedTask);
        var first = lifecycle.ExecuteAsync("root", false, true, CancellationToken.None).AsTask();
        await entered.Task;
        var second = lifecycle.ExecuteAsync("root", false, true, CancellationToken.None).AsTask();
        await Assert.That(lifecycle.Loaded.Count).IsEqualTo(0);
        resume.SetResult();
        await Task.WhenAll(first, second);
        await Assert.That(lifecycle.Loaded.Count).IsEqualTo(expectedServices);
        await Assert.That(lifecycle.Installed.Count).IsEqualTo(expectedServices);
        await Assert.That(activations).IsEqualTo(expectedServices);
    }

    /// <summary>A null factory result cannot enter the dispatch snapshot.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task NullFactoryResultFails()
    {
        await using var lifecycle = new StaticExtensionLifecycle<string, string>(
            ["root"],
            static name => name,
            static _ => [],
            static (_, _) => ValueTask.FromResult<string>(null!),
            static _ => ValueTask.CompletedTask);
        await Assert.That(async () => await lifecycle.ExecuteAsync("root", false, true, CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(lifecycle.Loaded.Count).IsEqualTo(0);
    }
}
