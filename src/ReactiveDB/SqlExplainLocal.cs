// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Links a derived table to the operator that reads it.</summary>
/// <param name="Name">Internal relation name.</param>
/// <param name="Defined">Whether the relation was just bound instead of read.</param>
internal sealed record SqlExplainLocal(string Name, bool Defined);
