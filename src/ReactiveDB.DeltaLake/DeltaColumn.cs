// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Logical identity of a column and its name in data files.</summary>
/// <param name="Name">Logical name.</param>
/// <param name="Physical">Name in data files, or null when the bound file does not have the column.</param>
/// <param name="Id">Stable column identifier.</param>
/// <param name="Type">Nested mapping, or null when the value has no named fields.</param>
internal sealed record DeltaColumn(string Name, string? Physical, long Id, DeltaColumnType? Type);
