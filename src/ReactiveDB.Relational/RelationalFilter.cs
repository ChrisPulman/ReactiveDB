// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Describes one parameterized column comparison in a relational scan.</summary>
/// <param name="Column">Column identifier.</param>
/// <param name="Comparison">Comparison operator.</param>
/// <param name="Value">Parameter value; null and DBNull support only equality and inequality.</param>
[System.Diagnostics.DebuggerDisplay("{Column} {Comparison}")]
public sealed record RelationalFilter(string Column, RelationalComparison Comparison, object? Value);
