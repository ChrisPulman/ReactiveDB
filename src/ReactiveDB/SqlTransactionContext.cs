// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Owns the temporal values and identity of one transaction or statement.</summary>
internal sealed class SqlTransactionContext
{
    /// <summary>Process-wide atomic identity allocator.</summary>
    private static ulong _next;

    /// <summary>Gets the UTC transaction start at SQL timestamp precision.</summary>
    internal DateTime Started { get; private init; } = CaptureStart();

    /// <summary>Gets the UTC instant captured for this statement independently of transaction start.</summary>
    internal DateTime StatementStarted { get; } = CaptureStart();

    /// <summary>Gets the unique unsigned identity, independent of wall time.</summary>
    internal ulong Identity { get; private init; } = Interlocked.Increment(ref _next);

    /// <summary>Gets the unsigned identifier shared by one statement.</summary>
    internal ulong QueryIdentity { get; } = Interlocked.Increment(ref _next);

    /// <summary>Gets the original statement text, when this is a statement context.</summary>
    internal string? Query { get; private init; }

    /// <summary>Gets the handle supplying session functions to mutation expressions.</summary>
    internal SqlConnectionRandom? Connection { get; private init; }

    /// <summary>Creates a statement while preserving the enclosing transaction.</summary>
    /// <param name="sql">Original command text.</param>
    /// <param name="connection">Handle for mutation expressions.</param>
    /// <returns>Independent statement values.</returns>
    internal SqlTransactionContext Statement(string sql, SqlConnectionRandom? connection = null) =>
        new() { Started = Started, Identity = Identity, Query = sql, Connection = connection };

    /// <summary>Captures the same instant for both a clock read and a timestamp write.</summary>
    /// <returns>UTC clock at microsecond precision.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static DateTime CaptureStart()
    {
        var utc = TimeProvider.System.GetUtcNow().UtcDateTime;
        return utc.AddTicks(-(utc.Ticks % TimeSpan.TicksPerMicrosecond));
    }
}
