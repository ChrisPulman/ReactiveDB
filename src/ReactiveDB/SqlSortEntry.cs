// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>A stable sort tuple and its original row.</summary>
/// <param name="Position">Input ordinal used to break peers.</param>
/// <param name="Keys">SQL order keys.</param>
/// <param name="Payload">Original row.</param>
internal readonly record struct SqlSortEntry(long Position, object?[] Keys, object? Payload);
