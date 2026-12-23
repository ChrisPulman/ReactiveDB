// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Describes a structured table in an Excel worksheet.</summary>
/// <param name="Name">The table display name.</param>
/// <param name="SheetName">The containing worksheet name.</param>
/// <param name="Reference">The inclusive A1 rectangle occupied by the table.</param>
/// <param name="Columns">Column names in worksheet order.</param>
/// <param name="HeaderRowCount">Number of header rows, either zero or one.</param>
/// <param name="TotalsRowCount">Number of totals rows, either zero or one.</param>
[System.Diagnostics.DebuggerDisplay("{Name,nq} ({SheetName,nq}!{Reference,nq})")]
public sealed record ExcelTable(
    string Name,
    string SheetName,
    string Reference,
    IReadOnlyList<string> Columns,
    int HeaderRowCount,
    int TotalsRowCount);
