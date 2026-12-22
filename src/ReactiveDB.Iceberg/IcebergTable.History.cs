// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.Json;

namespace ReactiveDB;

/// <summary>Reads Iceberg metadata without opening implicit filesystem or network resources.</summary>
public static partial class IcebergTable
{
    /// <summary>Selects the last snapshot-log entry at or before a timestamp.</summary>
    /// <param name="root">Metadata root.</param>
    /// <param name="timestamp">Requested Unix timestamp in milliseconds.</param>
    /// <param name="cancellationToken">Cancellation signal.</param>
    /// <returns>The historical snapshot identifier, or null when no entry qualifies.</returns>
    /// <exception cref="FormatException">The snapshot log is malformed or its timestamps decrease.</exception>
    private static long? SelectAt(JsonElement root, long timestamp, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!root.TryGetProperty("snapshot-log", out var log))
        {
            return null;
        }

        if (log.ValueKind != JsonValueKind.Array)
        {
            throw new FormatException("Iceberg snapshot-log must be an array.");
        }

        long? selected = null;
        long? previousTimestamp = null;
        foreach (var entry in log.EnumerateArray())
        {
            cancellationToken.ThrowIfCancellationRequested();
            var loggedTimestamp = RequiredInteger(entry, "timestamp-ms");
            var identifier = RequiredInteger(entry, "snapshot-id");
            if (identifier < 0)
            {
                throw new FormatException("Iceberg snapshot-log identifiers must be nonnegative.");
            }

            if (previousTimestamp.HasValue && loggedTimestamp < previousTimestamp.Value)
            {
                throw new FormatException("Iceberg snapshot-log timestamps must not decrease.");
            }

            previousTimestamp = loggedTimestamp;
            if (loggedTimestamp <= timestamp)
            {
                selected = identifier;
            }
        }

        return selected;
    }
}
