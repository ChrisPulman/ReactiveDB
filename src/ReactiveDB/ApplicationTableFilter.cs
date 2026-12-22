// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Describes an advisory comparison against a table function column.</summary>
/// <param name="Column">Zero-based column ordinal.</param>
/// <param name="Operator">SQL comparison operator.</param>
/// <param name="Value">Non-null literal operand.</param>
[System.Diagnostics.DebuggerDisplay("Column = {Column}, Operator = {Operator}")]
public sealed record ApplicationTableFilter(int Column, string Operator, object Value);
