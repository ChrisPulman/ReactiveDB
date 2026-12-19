// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Holds one runtime row count reported by EXPLAIN ANALYZE.</summary>
internal sealed class SqlExplainCounter
{
    /// <summary>Rows observed by the current execution.</summary>
    private long _rows;

    /// <summary>Gets the rows observed by the current execution.</summary>
    internal long Rows => Interlocked.Read(ref _rows);

    /// <summary>Clears the count before an execution starts.</summary>
    internal void Reset() => _ = Interlocked.Exchange(ref _rows, 0);

    /// <summary>Adds observed rows.</summary>
    /// <param name="count">Rows to add.</param>
    internal void Add(long count) => _ = Interlocked.Add(ref _rows, count);
}
