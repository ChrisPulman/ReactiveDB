// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Describes an ordering key for a relational scan.</summary>
/// <param name="Column">Column identifier.</param>
/// <param name="Descending">Whether to order descending instead of ascending.</param>
[System.Diagnostics.DebuggerDisplay("{Column}, Descending = {Descending}")]
public sealed record RelationalOrder(string Column, bool Descending);
