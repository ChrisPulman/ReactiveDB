// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies host grants and atomic rollback of extension reservations.</summary>
public sealed class ExtensionHostPolicyTests
{
    /// <summary>Write grant.</summary>
    private const string Write = "write";

    /// <summary>Memory boundary.</summary>
    private const int MemoryLimit = 10;

    /// <summary>Concurrent reservation boundary.</summary>
    private const int ConcurrencyLimit = 2;

    /// <summary>Concurrent callers.</summary>
    private const int Workers = 20;

    /// <summary>Default deny precedes activation, while explicit grants use immutable scoped settings.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task GrantsAndSnapshots()
    {
        var settings = new Dictionary<string, string> { ["mode"] = "read" };
        var grants = new List<string> { "read" };
        var policy = new ExtensionHostPolicy(grants, settings, MemoryLimit, 1);
        settings["mode"] = Write;
        grants.Add(Write);
        await Assert.That(() => policy.Demand([Write])).Throws<InvalidOperationException>();
        await Assert.That(policy.Activate(["read"], MemoryLimit, static config => config["mode"])).IsEqualTo("read");
        await Assert.That(policy.Budget.Usage).IsEqualTo((0L, 0));
        var deny = new ExtensionHostPolicy([], new Dictionary<string, string>(), 0, 0);
        deny.Demand([]);
        await Assert.That(() => deny.Demand(["read"])).Throws<InvalidOperationException>();
        await Assert.That(() => deny.Budget.Reserve(0)).Throws<InvalidOperationException>();
    }

    /// <summary>Factory errors and failed reservations preserve accounting.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task RollbackAndLimits()
    {
        var policy = new ExtensionHostPolicy([], new Dictionary<string, string>(), long.MaxValue, ConcurrencyLimit);
        await Assert.That(() => policy.Activate<int>([], 1, static _ => throw new InvalidOperationException())).Throws<InvalidOperationException>();
        await Assert.That(policy.Budget.Usage).IsEqualTo((0L, 0));
        using (var first = policy.Budget.Reserve(long.MaxValue))
        {
            await Assert.That(() => policy.Budget.Reserve(1)).Throws<InvalidOperationException>();
            using var second = policy.Budget.Reserve(0);
            await Assert.That(() => policy.Budget.Reserve(0)).Throws<InvalidOperationException>();
            await Assert.That(policy.Budget.Usage).IsEqualTo((long.MaxValue, ConcurrencyLimit));
        }

        await Assert.That(policy.Budget.Usage).IsEqualTo((0L, 0));
    }

    /// <summary>Concurrent reserve attempts cannot exceed either bound and disposal is idempotent.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task ConcurrentAccounting()
    {
        var policy = new ExtensionHostPolicy([], new Dictionary<string, string>(), 1, 1);
        var lease = policy.Budget.Reserve(1);
        var attempts = new Task[Workers];
        for (var i = 0; i < Workers; i++)
        {
            attempts[i] = Task.Run(async () =>
            {
                await Assert.That(() => policy.Budget.Reserve(0)).Throws<InvalidOperationException>();
            });
        }

        await Task.WhenAll(attempts);
        for (var i = 0; i < Workers; i++)
        {
            attempts[i] = Task.Run(lease.Dispose);
        }

        await Task.WhenAll(attempts);
        await Assert.That(policy.Budget.Usage).IsEqualTo((0L, 0));
        using var next = policy.Budget.Reserve(1);
        await Assert.That(policy.Budget.Usage).IsEqualTo((1L, 1));
    }

    /// <summary>Invalid input cannot enter host state.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task InvalidInputs()
    {
        var empty = new Dictionary<string, string>();
        await Assert.That(() => new ExtensionHostPolicy(null!, empty, 0, 0)).Throws<ArgumentNullException>();
        await Assert.That(static () => new ExtensionHostPolicy([], null!, 0, 0)).Throws<ArgumentNullException>();
        await Assert.That(() => new ExtensionHostPolicy([], empty, -1, 0)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => new ExtensionHostPolicy([], empty, 0, -1)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => new ExtensionHostPolicy([" "], empty, 0, 0)).Throws<ArgumentException>();
        await Assert.That(static () => new ExtensionHostPolicy([], new Dictionary<string, string> { [" "] = "x" }, 0, 0)).Throws<ArgumentException>();
        await Assert.That(static () => new ExtensionHostPolicy([], new Dictionary<string, string> { ["x"] = null! }, 0, 0)).Throws<ArgumentNullException>();
        var policy = new ExtensionHostPolicy([], empty, 0, 0);
        await Assert.That(() => policy.Demand(null!)).Throws<ArgumentNullException>();
        await Assert.That(() => policy.Demand([" "])).Throws<ArgumentException>();
        await Assert.That(() => policy.Activate<int>([], 0, null!)).Throws<ArgumentNullException>();
        await Assert.That(() => policy.Budget.Reserve(-1)).Throws<ArgumentOutOfRangeException>();
    }
}
