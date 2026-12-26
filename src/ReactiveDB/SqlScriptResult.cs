// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>One materialized query or RETURNING result, including empty row sets.</summary>
/// <param name="StatementOrdinal">One-based position among nonempty statements.</param>
/// <param name="Rows">Projected rows in execution order.</param>
[System.Diagnostics.DebuggerDisplay("Statement {StatementOrdinal}, Rows = {Rows.Count}")]
public sealed record SqlScriptResult(int StatementOrdinal, IReadOnlyList<IReadOnlyDictionary<string, object?>> Rows);
