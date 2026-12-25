// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Schema;

/// <summary>A number generator.</summary>
/// <param name="Item">Catalog entry.</param>
/// <param name="Start">First value.</param>
/// <param name="Increment">Difference between values.</param>
/// <param name="Minimum">Smallest value.</param>
/// <param name="Maximum">Largest value.</param>
/// <param name="Cycles">Whether it starts again after the last value.</param>
/// <param name="Current">Last value handed out, or reserved by a server that reserves several at once. Null when it is unused or unknown.</param>
/// <param name="Owner">Column that owns it, or null.</param>
/// <param name="Definition">SQL that recreates it.</param>
internal sealed record SequenceDetails(
    CatalogItem Item,
    Int128 Start,
    Int128 Increment,
    Int128 Minimum,
    Int128 Maximum,
    bool Cycles,
    Int128? Current,
    string? Owner,
    string? Definition);
