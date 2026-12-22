// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Reads batches of schema-width rows for an application table function.</summary>
/// <param name="scan">Arguments and advisory pushdown hints.</param>
/// <param name="cancellationToken">Scan cancellation.</param>
/// <returns>An asynchronous sequence of row batches; empty batches are allowed.</returns>
public delegate IAsyncEnumerable<IReadOnlyList<object?[]>> ApplicationTableReader(ApplicationTableScan scan, CancellationToken cancellationToken);
