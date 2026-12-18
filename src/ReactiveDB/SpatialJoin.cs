// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Streams exact matches after inclusive envelope candidate pruning.</summary>
internal static class SpatialJoin
{
    /// <summary>Joins probe envelopes to an indexed snapshot in probe then packing order.</summary>
    /// <typeparam name="TLeft">Probe key type.</typeparam>
    /// <typeparam name="TRight">Indexed key type.</typeparam>
    /// <param name="left">Streaming probe envelopes.</param>
    /// <param name="right">Indexed snapshot.</param>
    /// <param name="predicate">Exact predicate; true results must imply envelope intersection.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Matching key pairs, without materializing the complete join.</returns>
    internal static IEnumerable<(TLeft Left, TRight Right)> Execute<TLeft, TRight>(
        IEnumerable<KeyValuePair<TLeft, SpatialEnvelope>> left,
        SpatialEnvelopeIndex<TRight> right,
        Func<TLeft, TRight, bool> predicate,
        CancellationToken cancellationToken)
        where TLeft : notnull
        where TRight : notnull
    {
        ArgumentNullException.ThrowIfNull(left);
        ArgumentNullException.ThrowIfNull(right);
        ArgumentNullException.ThrowIfNull(predicate);
        return Iterate();

        IEnumerable<(TLeft Left, TRight Right)> Iterate()
        {
            cancellationToken.ThrowIfCancellationRequested();
            var candidates = new List<int>();
            foreach (var probe in left)
            {
                cancellationToken.ThrowIfCancellationRequested();
                ArgumentNullException.ThrowIfNull(probe.Key);
                right.SearchIndices(probe.Value, candidates, cancellationToken);
                foreach (var position in candidates)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var candidate = right.KeyAt(position);
                    var matches = predicate(probe.Key, candidate);
                    cancellationToken.ThrowIfCancellationRequested();
                    if (matches)
                    {
                        yield return (probe.Key, candidate);
                    }
                }
            }

            cancellationToken.ThrowIfCancellationRequested();
        }
    }
}
