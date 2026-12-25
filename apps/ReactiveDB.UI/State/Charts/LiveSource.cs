// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveUI.Primitives;

namespace ReactiveDB.UI.State.Charts;

/// <summary>Counts the changes of a source with one subscription for all of its tiles.</summary>
internal sealed class LiveSource : IDisposable
{
    /// <summary>Several commits within this time count as one change.</summary>
    private static readonly TimeSpan Interval = TimeSpan.FromMilliseconds(500);

    /// <summary>Ends the subscription.</summary>
    private IDisposable? _subscription;

    /// <summary>Number of changes.</summary>
    private long _version;

    /// <summary>Gets the number of reported changes.</summary>
    internal long Version => Interlocked.Read(ref _version);

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public void Dispose() => _subscription?.Dispose();

    /// <summary>Observes a source.</summary>
    /// <param name="session">Source.</param>
    /// <returns>The counter, or null when the source reports no changes.</returns>
    internal static LiveSource? Create(IDataSession session)
    {
        if (session.Changes is not { } changes)
        {
            return null;
        }

        var source = new LiveSource();
        source._subscription = changes.Sample(Interval).Subscribe(_ => Interlocked.Increment(ref source._version));
        return source;
    }
}
