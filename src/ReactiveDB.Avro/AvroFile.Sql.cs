// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace ReactiveDB;

/// <summary>Explicit SQL adapter registration.</summary>
public static partial class AvroFile
{
    /// <summary>Creates a local SQL reader with an explicit ordered column layout. Unsupported format features retain their decoder diagnostics.</summary>
    /// <param name="columns">Ordered SQL column declarations.</param>
    /// <returns>The decoder to register under the format's SQL reader name.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static SqlFileReader CreateSqlReader(IReadOnlyDictionary<string, string> columns) => SqlManagedRecords.Create(columns, ReadSqlRecords);

    /// <summary>Owns the authorized input for the lifetime of the scan.</summary>
    /// <param name="context">Granted input context.</param>
    /// <param name="token">Query cancellation.</param>
    /// <returns>Decoded records.</returns>
    private static async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> ReadSqlRecords(SqlFileReaderContext context, [EnumeratorCancellation] CancellationToken token)
    {
        await using var stream = context.Open();
        await foreach (var record in ReadLogicalAsync(stream, token).WithCancellation(token).ConfigureAwait(false))
        {
            yield return record;
        }
    }
}
