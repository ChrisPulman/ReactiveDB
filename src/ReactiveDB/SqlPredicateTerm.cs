// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>One top-level conjunct of a WHERE clause whose evaluation cannot fail.</summary>
/// <param name="Text">Original conjunct text.</param>
/// <param name="Kind">Recognized form.</param>
/// <param name="Offset">Column position.</param>
/// <param name="Key">Typed equality key.</param>
/// <param name="Keys">Distinct typed non-null list keys.</param>
/// <param name="Function">Canonical transformation applied to the source column.</param>
internal sealed record SqlPredicateTerm(string Text, SqlPredicateKind Kind, int Offset, object? Key = null, HashSet<object>? Keys = null, string? Function = null);
