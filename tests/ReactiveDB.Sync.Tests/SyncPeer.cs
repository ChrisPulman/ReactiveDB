// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using System.Text.Json;

namespace ReactiveDB.Sync.Tests;

/// <summary>Answers paged requests from a store in the same process and can shorten or interrupt them.</summary>
/// <param name="source">Store of the peer.</param>
internal sealed class SyncPeer(SyncStore source)
{
    /// <summary>Base name of the operations.</summary>
    internal const string Operation = "factory.changes";

    /// <summary>Gets or sets the change of each response: it receives the number of the request and the page, and can throw.</summary>
    internal Func<int, IReadOnlyList<SyncChange>, IReadOnlyList<SyncChange>> Respond { get; set; } = static (_, page) => page;

    /// <summary>Gets the size of each delivered page.</summary>
    internal List<int> Pages { get; } = [];

    /// <summary>Gets or sets how many observations a pull receives before its stream ends.</summary>
    internal int Observations { get; set; } = 1;

    /// <summary>Lets a store pull from this peer until the observations end.</summary>
    /// <param name="destination">Importing store.</param>
    /// <returns>Import completion.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal Task PullAsync(SyncStore destination) => destination.PullAsync(Operation, WatchAsync, ExecuteAsync, CancellationToken.None);

    /// <summary>Reads the first encoded state of a store.</summary>
    /// <param name="store">Observed store.</param>
    /// <returns>Rows of the response.</returns>
    private static async Task<ImmutableArray<ImmutableDictionary<string, object?>>> ReadPositionsAsync(SyncStore store)
    {
        var rows = ImmutableArray.CreateBuilder<ImmutableDictionary<string, object?>>();
        await using var updates = store.WatchAsync(false, CancellationToken.None).GetAsyncEnumerator();
        await Assert.That(await updates.MoveNextAsync()).IsTrue();
        using var document = JsonDocument.Parse(updates.Current.Rows);
        foreach (var item in document.RootElement.EnumerateArray())
        {
            var row = ImmutableDictionary.CreateBuilder<string, object?>();
            foreach (var property in item.EnumerateObject())
            {
                row.Add(property.Name, property.Value.ValueKind == JsonValueKind.Number ? property.Value.GetInt64() : property.Value.GetString());
            }

            rows.Add(row.ToImmutable());
        }

        return rows.ToImmutable();
    }

    /// <summary>Observes the positions.</summary>
    /// <param name="name">Requested name.</param>
    /// <param name="token">Subscription cancellation.</param>
    /// <returns>Positions of the peer.</returns>
    private async IAsyncEnumerable<QueryObservation> WatchAsync(string name, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken token)
    {
        await Assert.That(name).IsEqualTo(SyncPages.PositionsName(Operation));
        for (var index = 0; index < Observations; index++)
        {
            token.ThrowIfCancellationRequested();
            yield return new(index, await ReadPositionsAsync(source));
        }
    }

    /// <summary>Answers a page request.</summary>
    /// <param name="name">Requested name.</param>
    /// <param name="token">Request cancellation.</param>
    /// <returns>Encoded page.</returns>
    private async Task<byte[]> ExecuteAsync(string name, CancellationToken token)
    {
        var (replica, position) = SyncPages.ParsePage(Operation, name)!.Value;
        var page = Respond(Pages.Count, await source.ReadPageAsync(replica, position, token));
        Pages.Add(page.Count);
        return SyncPages.Encode(page);
    }
}
