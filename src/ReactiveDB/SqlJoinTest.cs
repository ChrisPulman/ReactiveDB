// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Bound three-valued predicate and optional asynchronous operand evaluation.</summary>
/// <param name="Test">Predicate over a candidate pair.</param>
/// <param name="Left">Computes values once when a probe has candidates.</param>
/// <param name="Prepare">Computes values that depend on each candidate.</param>
internal readonly record struct SqlJoinTest(
    Func<SqlJoinPair, bool?> Test,
    Func<SqlJoinPair, CancellationToken, ValueTask>? Left,
    Func<SqlJoinPair, CancellationToken, ValueTask>? Prepare);
