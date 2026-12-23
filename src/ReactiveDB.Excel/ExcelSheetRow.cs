// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Identifies the worksheet that supplied a physical row.</summary>
/// <param name="SheetName">Worksheet display name.</param>
/// <param name="Values">Cells in column order with gaps represented by nulls.</param>
[System.Diagnostics.DebuggerDisplay("{SheetName} ({Values.Length} cells)")]
public readonly record struct ExcelSheetRow(string SheetName, object?[] Values);
