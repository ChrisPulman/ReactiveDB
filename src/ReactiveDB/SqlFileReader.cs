// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Explicitly registered managed SQL file decoder.</summary>
/// <param name="context">Host-authorized file context.</param>
/// <param name="cancellationToken">Query cancellation.</param>
/// <returns>Ordered column declarations and replayable rows.</returns>
public delegate ValueTask<SqlFileTable> SqlFileReader(SqlFileReaderContext context, CancellationToken cancellationToken);
