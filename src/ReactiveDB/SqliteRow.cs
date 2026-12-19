// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;

namespace ReactiveDB;

/// <summary>A physical table record. INTEGER PRIMARY KEY aliases are stored as null; use RowId for their value.</summary>
/// <param name="RowId">Signed SQLite row identifier.</param>
/// <param name="Values">Physical values: null, long, double, string, or byte array.</param>
[DebuggerDisplay("RowId = {RowId}, Values = {Values.Count}")]
public sealed record SqliteRow(long RowId, IReadOnlyList<object?> Values);
