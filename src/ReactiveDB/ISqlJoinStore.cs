// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Row = System.Collections.Generic.IReadOnlyDictionary<string, object?>;

namespace ReactiveDB;

/// <summary>Holds a join input that exceeded its resident allowance and probes it from temporary storage.</summary>
internal interface ISqlJoinStore : IDisposable
{
    /// <summary>Consumes the build input once.</summary>
    /// <param name="rows">Build rows in encounter order.</param>
    /// <param name="token">Statement cancellation.</param>
    /// <returns>Completion after the last row is stored.</returns>
    ValueTask BuildAsync(IAsyncEnumerable<Row> rows, CancellationToken token);

    /// <summary>Joins the probe input against the stored rows.</summary>
    /// <param name="token">Statement cancellation.</param>
    /// <returns>Matching and preserved rows in the order of the row engine.</returns>
    IAsyncEnumerable<SqlJoinPair> ProbeAsync(CancellationToken token);
}
