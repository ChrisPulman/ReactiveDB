// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data;

/// <summary>The outcome of a script.</summary>
/// <param name="Rows">Lazy rows of the final statement, or null for a command.</param>
/// <param name="Affected">Rows changed by all statements, also by those that return rows.</param>
/// <param name="Statements">Number of statements submitted.</param>
internal sealed record ExecutionResult(ResultSet? Rows, long Affected, int Statements);
