// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>A managed decoder's ordered SQL table.</summary>
/// <param name="Names">Column names.</param>
/// <param name="Types">SQL declarations in column order.</param>
/// <param name="Rows">Decoded rows.</param>
[System.Diagnostics.DebuggerDisplay("Columns = {Names.Length}")]
public sealed record SqlFileTable(string[] Names, string?[] Types, IAsyncEnumerable<object?[]> Rows);
