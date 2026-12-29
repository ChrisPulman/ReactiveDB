// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.PowerLoss;

namespace ReactiveDB.Sync.Tests;

/// <summary>Checks that three replicas converge through pages, whatever happened before.</summary>
public sealed class SyncConvergenceTests
{
    /// <summary>Number of replicas.</summary>
    private const int Replicas = 3;

    /// <summary>Number of different keys, and the longest shortened page.</summary>
    private const int Keys = 5;

    /// <summary>One of so many actions is a restart, a single change, or a pull. One of so many requests fails.</summary>
    private const int Actions = 8;

    /// <summary>Final pulls: the first replica collects everything, then the others read it from there.</summary>
    private static readonly (int Target, int Source)[] Exchange = [(0, 1), (0, Replicas - 1), (1, 0), (Replicas - 1, 0)];

    /// <summary>Three replicas converge after random edits, short pages, interruptions, single changes out of order and restarts.</summary>
    /// <param name="seed">Seed of the actions.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(1)]
    [Arguments(2)]
    [Arguments(3)]
    [Arguments(4)]
    public async Task ThreeReplicasConverge(int seed)
    {
        const int steps = 250;
        var random = new SeededSequence(seed);
        var directory = Directory.CreateTempSubdirectory("reactivedb-sync-");
        var stores = new List<SyncStore>();
        try
        {
            for (var index = 0; index < Replicas; index++)
            {
                stores.Add(await OpenAsync(directory, index));
            }

            for (var step = 0; step < steps; step++)
            {
                await ActAsync(directory, stores, random, step);
            }

            foreach (var (target, source) in Exchange)
            {
                await new SyncPeer(stores[source]).PullAsync(stores[target]);
            }

            var expected = stores[0].Export();
            await Assert.That(expected.Length).IsGreaterThan(steps / Replicas);
            foreach (var store in stores)
            {
                await Assert.That(new HashSet<SyncChange>(store.Export()).SetEquals(expected)).IsTrue();
                await Assert.That(new HashSet<KeyValuePair<string, SyncChange>>(store.Snapshot()).SetEquals(stores[0].Snapshot())).IsTrue();
            }
        }
        finally
        {
            foreach (var store in stores)
            {
                await store.DisposeAsync();
            }

            directory.Delete(true);
        }
    }

    /// <summary>Executes one random action.</summary>
    /// <param name="directory">Files of the replicas.</param>
    /// <param name="stores">Open replicas.</param>
    /// <param name="random">Seeded source.</param>
    /// <param name="step">Number of the action.</param>
    /// <returns>Action completion.</returns>
    private static async Task ActAsync(DirectoryInfo directory, List<SyncStore> stores, SeededSequence random, int step)
    {
        var target = random.Next(0, Replicas);
        var source = stores[(target + random.Next(1, Replicas)) % Replicas];
        var history = source.Export();
        switch (random.Next(0, Actions))
        {
            case 0:
            {
                await stores[target].DisposeAsync();
                stores[target] = await OpenAsync(directory, target);
                break;
            }

            case 1 when !history.IsEmpty:
            {
                _ = await stores[target].ApplyAsync([history[random.Next(0, history.Length)]]);
                break;
            }

            case 1 + 1:
            {
                await new SyncPeer(source) { Respond = (_, page) => Interrupt(random, page) }.PullAsync(stores[target]);
                break;
            }

            default:
            {
                _ = await stores[target].SetAsync($"key-{random.Next(0, Keys)}", random.Next(0, Keys) == 0 ? null : $"{target}-{step}");
                break;
            }
        }
    }

    /// <summary>Fails a request or shortens its page.</summary>
    /// <param name="random">Seeded source.</param>
    /// <param name="page">Complete page.</param>
    /// <returns>Leading changes.</returns>
    /// <exception cref="IOException">Simulated disconnect.</exception>
    private static SyncChange[] Interrupt(SeededSequence random, IReadOnlyList<SyncChange> page)
    {
        if (random.Next(0, Actions) == 0)
        {
            throw new IOException("Injected disconnect.");
        }

        var count = Math.Min(page.Count, random.Next(1, Keys));
        var leading = new SyncChange[count];
        for (var index = 0; index < count; index++)
        {
            leading[index] = page[index];
        }

        return leading;
    }

    /// <summary>Opens a replica.</summary>
    /// <param name="directory">Files of the replicas.</param>
    /// <param name="index">Number of the replica.</param>
    /// <returns>Open store.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static ValueTask<SyncStore> OpenAsync(DirectoryInfo directory, int index) =>
        SyncStore.OpenAsync(Path.Combine(directory.FullName, $"{index}.dbrx"), new(index + 1, 0, 0, new byte[sizeof(long)]));
}
