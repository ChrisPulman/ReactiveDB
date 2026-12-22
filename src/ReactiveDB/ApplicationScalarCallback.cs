// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Executes a trusted synchronous application scalar function.</summary>
/// <param name="arguments">Ordered argument values, available only for the duration of the call.</param>
/// <param name="cancellationToken">Cancellation signal for the current execution.</param>
/// <returns>The function result, or null for SQL NULL.</returns>
public delegate object? ApplicationScalarCallback(ReadOnlySpan<object?> arguments, CancellationToken cancellationToken);
