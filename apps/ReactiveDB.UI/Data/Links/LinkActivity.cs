// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveUI.Primitives;
using ReactiveUI.Primitives.Signals;

namespace ReactiveDB.UI.Data.Links;

/// <summary>Keeps the latest requests of a shared database. Its length is fixed, so a busy server does not use more memory.</summary>
internal sealed class LinkActivity : IDisposable
{
    /// <summary>Kept requests.</summary>
    internal const int Capacity = 500;

    /// <summary>Protects the entries.</summary>
    private readonly Lock _gate = new();

    /// <summary>Latest entries, oldest first from <see cref="_next"/> on once the buffer is full.</summary>
    private readonly LinkCall?[] _calls = new LinkCall?[Capacity];

    /// <summary>Position of the next entry.</summary>
    private int _next;

    /// <summary>Requests since the application started, including those that are no longer kept.</summary>
    private long _total;

    /// <summary>Gets a signal raised after an entry was added, on the thread of the server.</summary>
    internal Signal<RxVoid> Changed { get; } = new();

    /// <summary>Gets the number of requests, including those that are no longer kept.</summary>
    internal long Total => Interlocked.Read(ref _total);

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public void Dispose() => Changed.Dispose();

    /// <summary>Adds an entry and drops the oldest one when the list is full.</summary>
    /// <param name="call">Request.</param>
    internal void Add(LinkCall call)
    {
        lock (_gate)
        {
            _calls[_next] = call;
            _next = (_next + 1) % Capacity;
        }

        _ = Interlocked.Increment(ref _total);
        Changed.OnNext(RxVoid.Default);
    }

    /// <summary>Forgets every entry.</summary>
    internal void Clear()
    {
        lock (_gate)
        {
            Array.Clear(_calls);
            _next = 0;
        }

        _ = Interlocked.Exchange(ref _total, 0);
        Changed.OnNext(RxVoid.Default);
    }

    /// <summary>Copies the entries.</summary>
    /// <returns>Requests, newest first.</returns>
    internal LinkCall[] Latest()
    {
        var latest = new List<LinkCall>(Capacity);
        lock (_gate)
        {
            for (var offset = 1; offset <= Capacity; offset++)
            {
                if (_calls[(_next - offset + Capacity) % Capacity] is not { } call)
                {
                    break;
                }

                latest.Add(call);
            }
        }

        return [.. latest];
    }
}
