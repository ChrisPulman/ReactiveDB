// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Describes a structured table to create while writing a worksheet.</summary>
/// <param name="Name">Workbook-unique table name.</param>
/// <param name="Columns">Column names in worksheet order.</param>
[System.Diagnostics.DebuggerDisplay("{Name,nq}")]
public sealed record ExcelTableOptions(string Name, IReadOnlyList<string> Columns);
