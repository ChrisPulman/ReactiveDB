// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Threading.Channels;

namespace ReactiveDB;

/// <summary>Collects bounded channel batches for a single ingestion worker.</summary>
internal static class IngestionBatch
{
    /// <summary>Collects entries until the size, deadline or closure boundary.</summary>
    /// <typeparam name="T">Channel item type.</typeparam>
    /// <param name="reader">Single consumer of admitted items.</param>
    /// <param name="batchSize">Maximum entry count.</param>
    /// <param name="delay">Maximum wait for additional entries.</param>
    /// <param name="entries">Current batch.</param>
    /// <returns>Collection completion.</returns>
    internal static async ValueTask CollectAsync<T>(ChannelReader<T> reader, int batchSize, TimeSpan delay, List<T> entries)
    {
        using var deadline = new CancellationTokenSource(delay);
        while (true)
        {
            while (entries.Count < batchSize && reader.TryRead(out var entry))
            {
                entries.Add(entry);
            }

            if (entries.Count == batchSize || delay == TimeSpan.Zero)
            {
                break;
            }

            try
            {
                if (!await reader.WaitToReadAsync(deadline.Token).ConfigureAwait(false))
                {
                    break;
                }

                deadline.Token.ThrowIfCancellationRequested();
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }
}
