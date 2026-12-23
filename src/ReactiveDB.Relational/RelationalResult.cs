// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>A value from a particular row and result set of a relational query.</summary>
/// <typeparam name="T">Row value type.</typeparam>
/// <param name="ResultIndex">Zero-based result-set index, including empty sets.</param>
/// <param name="RowIndex">Zero-based row index within the result set.</param>
/// <param name="Value">Detached or projected row value.</param>
[System.Diagnostics.DebuggerDisplay("Result = {ResultIndex}, Row = {RowIndex}")]
public readonly record struct RelationalResult<T>(int ResultIndex, long RowIndex, T Value);
